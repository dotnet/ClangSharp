// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ClangSharp.Abstractions;
using ClangSharp.CSharp;
using ClangSharp.Interop;
using ClangSharp.XML;
using static ClangSharp.Interop.CX_AttrKind;
using static ClangSharp.Interop.CX_CXXAccessSpecifier;
using static ClangSharp.Interop.CX_StmtClass;
using static ClangSharp.Interop.CX_UnaryExprOrTypeTrait;
using static ClangSharp.Interop.CXBinaryOperatorKind;
using static ClangSharp.Interop.CXCallingConv;
using static ClangSharp.Interop.CXDiagnosticSeverity;
using static ClangSharp.Interop.CXEvalResultKind;
using static ClangSharp.Interop.CXTemplateArgumentKind;
using static ClangSharp.Interop.CXTranslationUnit_Flags;
using static ClangSharp.Interop.CXTypeKind;
using static ClangSharp.Interop.CXUnaryOperatorKind;

namespace ClangSharp;

public sealed partial class PInvokeGenerator : IDisposable
{
    private const int DefaultStreamWriterBufferSize = 1024;

    private const string AnonymousNamePrefix = "__Anonymous";
    private const string AnonymousBasePrefix = $"{AnonymousNamePrefix}Base_";
    private const string AnonymousEnumPrefix = $"{AnonymousNamePrefix}Enum_";
    private const string AnonymousFieldDeclPrefix = $"{AnonymousNamePrefix}FieldDecl_";
    private const string AnonymousRecordPrefix = $"{AnonymousNamePrefix}Record_";
    private const string AnonymousTypeKindTag = "_e__";

    // The [GeneratedCode] annotation emitted to mark output as generated. By default it rides on the
    // assembly (via [assembly: GeneratedCode]) when helper types are generated; --config
    // generate-generated-code=type instead annotates each generated top-level type, and =none emits
    // neither. The version is the ClangSharp assembly version (without any prerelease/build metadata) so
    // it is deterministic within a release and only churns the assembly/helper-type baselines on bump.
    private static readonly string GeneratedCodeAttribute = $"GeneratedCode(\"ClangSharp\", \"{typeof(PInvokeGenerator).Assembly.GetName().Version?.ToString() ?? ""}\")";

    private static readonly Encoding s_defaultStreamWriterEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly SearchValues<char> s_lowercaseAsciiLetters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz");
    private static readonly char[] s_doubleQuoteSeparator = ['"'];
    private static readonly SearchValues<char> s_qualifiedNameSeparatorChars = SearchValues.Create(".:");

    private static string ExpectedClangVersion => $"version {clang.MajorVersion}.{clang.MinorVersion}";
    private static string ExpectedClangSharpVersion => ExpectedClangVersion; // change if necessary

    private readonly CXIndex _index;
    private readonly OutputBuilderFactory _outputBuilderFactory;
    private readonly Func<string, Stream> _outputStreamFactory;
    private readonly StringBuilder _fileContentsBuilder;
    private readonly HashSet<string> _visitedFiles;
    private readonly List<Diagnostic> _diagnostics;
    private readonly LinkedList<(Cursor Cursor, object? UserData)> _context;
    private readonly Dictionary<string, Guid> _uuidsToGenerate;
    private readonly Dictionary<string, string> _uuidNameOverrides;
    private readonly HashSet<string> _generatedUuids;
    private readonly PInvokeGeneratorConfiguration _config;
    private readonly Dictionary<NamedDecl, string> _cursorNames;
    private readonly Dictionary<(NamedDecl namedDecl, bool truncateForFunctionParameters), string> _cursorQualifiedNames;
    private readonly Dictionary<(Cursor? cursor, Cursor? context, Type type), (string typeName, string nativeTypeName)> _typeNames;
    private readonly Dictionary<string, HashSet<string>> _allValidNameRemappings;
    private readonly Dictionary<string, HashSet<string>> _traversedValidNameRemappings;
    private readonly Dictionary<CXXMethodDecl, uint> _overloadIndices;
    private readonly Dictionary<Cursor, uint> _isExcluded;
    private readonly Dictionary<string, bool> _topLevelClassHasGuidMember;
    private readonly Dictionary<string, bool> _topLevelClassIsUnsafe;
    private readonly Dictionary<string, HashSet<string>> _topLevelClassUsings;
    private readonly Dictionary<string, List<string>> _topLevelClassAttributes;
    private readonly Dictionary<CXFile, (nuint Address, nuint Length)> _fileContents;
    private readonly Dictionary<CXFile, (string Name, string FullName)> _fileNames;
    private readonly HashSet<string> _topLevelClassNames;

    // Top-level method-class output builders that should be emitted as a `struct` rather than a `class`.
    // Used by `generate-extern-variables` to render the synthesized `<Class>ManualImports` holder as a
    // struct, reusing the method-class wrapper without mutating the immutable configuration.
    private readonly HashSet<string> _topLevelStructNames;

    private readonly HashSet<string> _usedRemappings;
    private readonly HashSet<RecordDecl> _declashedRecordNames;
    private readonly HashSet<RecordDecl> _explicitSafetyRecords;
    private readonly Dictionary<EnumDecl, (EnumMemberStripKind Kind, string Text)> _enumMemberStrips;
    private readonly string _placeholderMacroType;

    // Compiled glob patterns for a given `--with-*`/`-i`/`-e` backing store, built once per store on
    // first use and keyed by the store instance. Non-glob configs cache an empty array, so the hot
    // path (an exact hash lookup miss followed by iterating this) pays effectively nothing.
    private readonly Dictionary<object, object> _globIndices = new(ReferenceEqualityComparer.Instance);

    private string _filePath;
    private string[] _clangCommandLineArgs;
    private CXTranslationUnit_Flags _translationFlags;
    private string? _currentClass;
    private string? _currentNamespace;
    private IOutputBuilder? _outputBuilder;
    private CSharpOutputBuilder? _testOutputBuilder;
    private CSharpOutputBuilder? _stmtOutputBuilder;
    private CSharpOutputBuilder? _testStmtOutputBuilder;
    private int _stmtOutputBuilderUsers;
    private int _testStmtOutputBuilderUsers;
    private int _outputBuilderUsers;
    private CXXRecordDecl? _cxxRecordDeclContext;
    private bool _warnedAboutDisabledMacroBindings;
    private bool _disposed;
    private bool _generatedObjCBindings;

    public PInvokeGenerator(PInvokeGeneratorConfiguration config, Func<string, Stream>? outputStreamFactory = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var clangVersion = string.Empty;

        try
        {
            clangVersion = clang.getClangVersion().ToString();
        }
        catch
        {
            Console.WriteLine();
            Console.WriteLine("*****IMPORTANT*****");
            Console.WriteLine($"Failed to resolve libClang.");
            Console.WriteLine("If you are running as a dotnet tool, you may need to manually copy the appropriate DLLs from NuGet due to limitations in the dotnet tool support. Please see https://github.com/dotnet/clangsharp for more details.");
            Console.WriteLine("*****IMPORTANT*****");
            Console.WriteLine();

            throw;
        }

        if (clangVersion.Contains(ExpectedClangVersion, StringComparison.Ordinal))
        {
            var clangSharpVersion = string.Empty;

            try
            {
                clangSharpVersion = clangsharp.getVersion().ToString();
            }
            catch
            {
                Console.WriteLine();
                Console.WriteLine("*****IMPORTANT*****");
                Console.WriteLine($"Failed to resolve libClangSharp.");
                Console.WriteLine("If you are running as a dotnet tool, you may need to manually copy the appropriate DLLs from NuGet due to limitations in the dotnet tool support. Please see https://github.com/dotnet/clangsharp for more details.");
                Console.WriteLine("*****IMPORTANT*****");
                Console.WriteLine();

                throw;
            }

            if (!clangSharpVersion.Contains(ExpectedClangSharpVersion, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Invalid libClang version. Returned string '{clangSharpVersion}' does not contain '{ExpectedClangSharpVersion}'");
            }

            _config = config;
            _index = CXIndex.Create();
            _outputBuilderFactory = new OutputBuilderFactory(this);
            _outputStreamFactory = outputStreamFactory ?? ((path) => {
                var directoryPath = Path.GetDirectoryName(path) ?? "";
                _ = Directory.CreateDirectory(directoryPath);
                return new FileStream(path, FileMode.Create);
            });
            _fileContentsBuilder = new StringBuilder();
            _visitedFiles = new HashSet<string>(StringComparer.Ordinal);
            _diagnostics = [];
            _context = new LinkedList<(Cursor, object?)>();
            _uuidsToGenerate = new Dictionary<string, Guid>(StringComparer.Ordinal);
            _uuidNameOverrides = new Dictionary<string, string>(StringComparer.Ordinal);
            _generatedUuids = new HashSet<string>(StringComparer.Ordinal);
            _cursorNames = [];
            _cursorQualifiedNames = [];
            _typeNames = [];
            _allValidNameRemappings = new Dictionary<string, HashSet<string>>(QualifiedNameComparer.Default) {
                ["intptr_t"] = ["IntPtr", "nint"],
                ["ptrdiff_t"] = ["IntPtr", "nint"],
                ["size_t"] = ["UIntPtr", "nuint"],
                ["ssize_t"] = ["IntPtr", "nint"],
                ["uintptr_t"] = ["UIntPtr", "nuint"],
                ["INT_PTR"] = ["IntPtr", "nint"],
                ["LONG_PTR"] = ["IntPtr", "nint"],
                ["SSIZE_T"] = ["IntPtr", "nint"],
                ["DWORD_PTR"] = ["UIntPtr", "nuint"],
                ["SIZE_T"] = ["UIntPtr", "nuint"],
                ["UINT_PTR"] = ["UIntPtr", "nuint"],
                ["ULONG_PTR"] = ["UIntPtr", "nuint"],
                ["int8_t"] = ["sbyte"],
                ["int16_t"] = ["short"],
                ["int32_t"] = ["int"],
                ["int64_t"] = ["long"],
                ["uint8_t"] = ["byte"],
                ["uint16_t"] = ["ushort"],
                ["uint32_t"] = ["uint"],
                ["uint64_t"] = ["ulong"],
                ["_GUID"] = ["Guid"],
            };
            _traversedValidNameRemappings = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            _overloadIndices = [];
            _isExcluded = [];
            _topLevelClassHasGuidMember = new Dictionary<string, bool>(StringComparer.Ordinal);
            _topLevelClassIsUnsafe = new Dictionary<string, bool>(StringComparer.Ordinal);
            _topLevelClassNames = new HashSet<string>(StringComparer.Ordinal);
            _topLevelStructNames = new HashSet<string>(StringComparer.Ordinal);
            _topLevelClassAttributes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            _fileContents = [];
            _fileNames = [];
            _topLevelClassUsings = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            _usedRemappings = new HashSet<string>(StringComparer.Ordinal);
            _declashedRecordNames = [];
            _explicitSafetyRecords = [];
            _enumMemberStrips = [];
            _filePath = "";
            _clangCommandLineArgs = [];
            _placeholderMacroType = GetPlaceholderMacroType();
        }
        else
        {
            throw new InvalidOperationException($"Invalid libClang version. Returned string '{clangVersion}' does not contain '{ExpectedClangVersion}'");
        }
    }

    ~PInvokeGenerator()
    {
        Dispose(isDisposing: false);
    }

    public PInvokeGeneratorConfiguration Config => _config;

    public (Cursor Cursor, object? UserData) CurrentContext
    {
        get
        {
            var currentContext = _context.Last;
            Debug.Assert(currentContext is not null);
            return currentContext.Value;
        }
    }

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public string FilePath => _filePath;

    public CXIndex IndexHandle => _index;

    public (Cursor Cursor, object? UserData) PreviousContext
    {
        get
        {
            var previousContext = _context.Last;
            Debug.Assert(previousContext is not null);

            previousContext = previousContext.Previous;
            Debug.Assert(previousContext is not null);

            return previousContext.Value;
        }
    }

    public void Dispose()
    {
        Dispose(isDisposing: true);
        GC.SuppressFinalize(this);
    }

    public void GenerateBindings(TranslationUnit translationUnit, string filePath, string[] clangCommandLineArgs, CXTranslationUnit_Flags translationFlags)
    {
        ArgumentNullException.ThrowIfNull(translationUnit);
        Debug.Assert(_outputBuilder is null);

        _filePath = filePath;
        _clangCommandLineArgs = clangCommandLineArgs;
        _translationFlags = translationFlags;

        // We need to clear any cached state from a previous translation unit as
        // native handle IDs or other info may have been reused if it was disposed.

        _context.Clear();
        _cursorNames.Clear();
        _explicitSafetyRecords.Clear();
        _cursorQualifiedNames.Clear();
        _typeNames.Clear();
        _overloadIndices.Clear();
        _isExcluded.Clear();
        _fileContents.Clear();
        _fileNames.Clear();

        if (translationUnit.Handle.NumDiagnostics != 0)
        {
            var errorDiagnostics = new StringBuilder();
            _ = errorDiagnostics.AppendLine($"The provided {nameof(CXTranslationUnit)} has the following diagnostics which prevent its use:");
            var invalidTranslationUnitHandle = false;

            for (uint i = 0; i < translationUnit.Handle.NumDiagnostics; ++i)
            {
                using var diagnostic = translationUnit.Handle.GetDiagnostic(i);

                if (diagnostic.Severity is CXDiagnostic_Error or CXDiagnostic_Fatal)
                {
                    invalidTranslationUnitHandle = true;
                    _ = errorDiagnostics.Append(' ', 4);
                    _ = errorDiagnostics.AppendLine(diagnostic.Format(CXDiagnostic.DefaultDisplayOptions).ToString());
                }
            }

            if (invalidTranslationUnitHandle)
            {
                throw new ArgumentOutOfRangeException(nameof(translationUnit), errorDiagnostics.ToString());
            }
        }

#pragma warning disable CA1031 // Do not catch general exception types

        try
        {
            if (_config.GenerateMacroBindings)
            {
                var fileContentsBuilder = _fileContentsBuilder;

                foreach (var cursor in translationUnit.TranslationUnitDecl.CursorChildren)
                {
                    if (cursor is PreprocessedEntity preprocessedEntity)
                    {
                        VisitPreprocessedEntity(preprocessedEntity);
                    }
                }

                var unsavedFileContents = fileContentsBuilder.ToString();
                _ = fileContentsBuilder.Clear();

                var translationUnitHandle = translationUnit.Handle;
                var file = translationUnitHandle.GetFile(_filePath);

                using var unsavedFile = CXUnsavedFile.Create(_filePath, translationUnitHandle, file, unsavedFileContents);
                var unsavedFiles = new CXUnsavedFile[] { unsavedFile };

                translationFlags = _translationFlags & ~CXTranslationUnit_DetailedPreprocessingRecord;
                var handle = CXTranslationUnit.Parse(IndexHandle, _filePath, _clangCommandLineArgs, unsavedFiles, translationFlags);

                using var nestedTranslationUnit = TranslationUnit.GetOrCreate(handle);
                Visit(nestedTranslationUnit.TranslationUnitDecl);
            }
            else
            {
                Visit(translationUnit.TranslationUnitDecl);
            }

            if (_config.LogPotentialTypedefRemappings)
            {
                foreach (var kvp in _traversedValidNameRemappings)
                {
                    var name = kvp.Key.AsSpan();
                    var remappings = kvp.Value;

                    if (name.Contains('<'))
                    {
                        var parts = name.Split('<');

                        if (parts.MoveNext())
                        {
                            var part = parts.Current;

                            if (parts.MoveNext())
                            {
                                name = name[part];
                            }
                        }
                    }

                    var remappedNamesLookup = _config._remappedNames.GetAlternateLookup<ReadOnlySpan<char>>();

                    if (!remappedNamesLookup.TryGetValue(name, out _))
                    {
                        var addDiag = true;

                        var smlName = name;
                        var lastSeparatorIndex = smlName.LastIndexOfAny(s_qualifiedNameSeparatorChars);

                        if (lastSeparatorIndex != -1)
                        {
                            smlName = smlName[(lastSeparatorIndex + 1)..];
                            addDiag = false;
                        }

                        if (!addDiag && !remappedNamesLookup.TryGetValue(smlName, out _))
                        {
                            addDiag = true;
                        }

                        if (addDiag)
                        {
                            var remappingsLookup = remappings.GetAlternateLookup<ReadOnlySpan<char>>();

                            if (!remappingsLookup.Contains(name) && !remappingsLookup.Contains(smlName))
                            {
                                AddDiagnostic(DiagnosticLevel.Info, $"Potential missing remapping '{name}'. {GetFoundRemappingString(name, remappings)}");
                            }
                        }
                    }
                }

                foreach (var kvp in _allValidNameRemappings)
                {
                    var name = kvp.Key;
                    var remappings = kvp.Value;

                    var remappedNamesLookup = _config._remappedNames.GetAlternateLookup<ReadOnlySpan<char>>();

                    if (remappedNamesLookup.TryGetValue(name, out var remappedName) && !remappings.Contains(remappedName) && (name != remappedName) && !_config.ForceRemappedNames.Contains(name))
                    {
                        var addDiag = true;

                        var smlName = name;
                        var lastSeparatorIndex = smlName.AsSpan().LastIndexOfAny(s_qualifiedNameSeparatorChars);

                        if (lastSeparatorIndex != -1)
                        {
                            smlName = smlName[(lastSeparatorIndex + 1)..];
                            addDiag = false;
                        }

                        if (!addDiag && remappedNamesLookup.TryGetValue(smlName, out remappedName) && !remappings.Contains(remappedName) && (smlName != remappedName) && !_config.ForceRemappedNames.Contains(smlName))
                        {
                            addDiag = true;
                        }

                        if (addDiag)
                        {
                            AddDiagnostic(DiagnosticLevel.Info, $"Potential invalid remapping '{name}={remappedName}'. {GetFoundRemappingString(name, remappings)}");
                        }
                    }
                }

                foreach (var name in _usedRemappings)
                {
                    var remappedName = _config.RemappedNames[name];

                    var allValidNameRemappingsLookup = _allValidNameRemappings.GetAlternateLookup<ReadOnlySpan<char>>();

                    if (!allValidNameRemappingsLookup.ContainsKey(name) && (name != remappedName) && !_config.ForceRemappedNames.Contains(name))
                    {
                        var addDiag = true;

                        var smlName = name;
                        var lastSeparatorIndex = smlName.AsSpan().LastIndexOfAny(s_qualifiedNameSeparatorChars);

                        if (lastSeparatorIndex != -1)
                        {
                            smlName = smlName[(lastSeparatorIndex + 1)..];
                            addDiag = false;
                        }

                        if (!addDiag && !allValidNameRemappingsLookup.ContainsKey(smlName) && (smlName != remappedName) && !_config.ForceRemappedNames.Contains(smlName))
                        {
                            addDiag = true;
                        }

                        if (addDiag)
                        {
                            AddDiagnostic(DiagnosticLevel.Info, $"Potential invalid remapping '{name}={remappedName}'. No remappings were found.");
                        }
                    }
                }

                static ReadOnlySpan<char> GetFoundRemappingString(ReadOnlySpan<char> name, HashSet<string> remappings)
                {
                    var recommendedRemappingString = "";
                    var recommendedRemapping = recommendedRemappingString.AsSpan();

                    if (remappings.Count == 1)
                    {
                        recommendedRemappingString = remappings.Single();
                        recommendedRemapping = recommendedRemappingString;
                    }

                    var remappingsLookup = remappings.GetAlternateLookup<ReadOnlySpan<char>>();

                    if (recommendedRemapping.IsWhiteSpace() && name.StartsWith('_'))
                    {
                        var remapping = name[1..];

                        if (remappingsLookup.Contains(remapping))
                        {
                            recommendedRemapping = remapping;
                            recommendedRemappingString = null;
                        }
                    }

                    if (recommendedRemapping.IsWhiteSpace() && name.StartsWith("tag", StringComparison.Ordinal))
                    {
                        var remapping = name[3..];

                        if (remappingsLookup.Contains(remapping))
                        {
                            recommendedRemapping = remapping;
                            recommendedRemappingString = null;
                        }
                    }

                    if (recommendedRemapping.IsWhiteSpace() && name.EndsWith('_'))
                    {
                        var remapping = name[..^1];

                        if (remappingsLookup.Contains(remapping))
                        {
                            recommendedRemapping = remapping;
                            recommendedRemappingString = null;
                        }
                    }

                    if (recommendedRemapping.IsWhiteSpace() && name.EndsWith("tag", StringComparison.Ordinal))
                    {
                        var remapping = name[..^3];

                        if (remappingsLookup.Contains(remapping))
                        {
                            recommendedRemapping = remapping;
                            recommendedRemappingString = null;
                        }
                    }

                    if (recommendedRemapping.IsWhiteSpace())
                    {
                        var remapping = name.ToString().ToUpperInvariant();

                        if (remappingsLookup.Contains(remapping))
                        {
                            recommendedRemappingString = remapping;
                            recommendedRemapping = recommendedRemappingString;
                        }
                    }

                    var result = "";
                    var remainingRemappings = (IEnumerable<string>)remappings;
                    var remainingString = "Found";

                    if (!recommendedRemapping.IsWhiteSpace())
                    {
                        result += $"Recommended remapping: '{name}={recommendedRemapping}'.";

                        if (remappings.Count == 1)
                        {
                            remainingRemappings = [];
                        }
                        else
                        {
                            result += ' ';
                            remainingRemappings = remappings.Except([recommendedRemappingString ?? recommendedRemapping.ToString()]);
                            remainingString = "Other";
                        }
                    }

                    if (remainingRemappings.Any())
                    {
                        result += $"{remainingString} typedefs: {string.Join("; ", remainingRemappings)}";
                    }

                    return result;
                }
            }
        }
        catch (Exception e)
        {
            var diagnostic = new Diagnostic(DiagnosticLevel.Error, e.ToString());
            _diagnostics.Add(diagnostic);

            // Generation was aborted mid-visit, leaving the transient output-builder state dangling.
            // Reset it so the generator still satisfies its `_outputBuilder is null` invariant on
            // disposal, rather than tripping the finalizer assert and crashing the test host.
            _outputBuilder = null;
            _testOutputBuilder = null;
            _stmtOutputBuilder = null;
            _testStmtOutputBuilder = null;
            _outputBuilderUsers = 0;
            _stmtOutputBuilderUsers = 0;
        }

#pragma warning restore CA1031 // Do not catch general exception types

        GC.KeepAlive(translationUnit);
    }

    private void AddDiagnostic(DiagnosticLevel level, string message)
    {
        var diagnostic = new Diagnostic(level, message);

        if (_diagnostics.Contains(diagnostic))
        {
            return;
        }

        _diagnostics.Add(diagnostic);
    }

    private void AddDiagnostic(DiagnosticLevel level, string message, Cursor? cursor)
    {
        var diagnostic = new Diagnostic(level, message, (cursor?.Location).GetValueOrDefault());

        if (_diagnostics.Contains(diagnostic))
        {
            return;
        }

        _diagnostics.Add(diagnostic);
    }

    private void AddUsingDirective(IOutputBuilder? outputBuilder, string namespaceName)
    {
        if (outputBuilder is null)
        {
            return;
        }

        var needsUsing = false;

        if (_currentNamespace is not null)
        {
            if (!_currentNamespace.StartsWith(namespaceName, StringComparison.Ordinal))
            {
                needsUsing = true;
            }
            else if ((_currentNamespace.Length > namespaceName.Length) && (_currentNamespace[namespaceName.Length] != '.'))
            {
                needsUsing = true;
            }
        }

        if (needsUsing)
        {
            outputBuilder.EmitUsingDirective(namespaceName);
        }
    }

    private void CloseOutputBuilder(Stream stream, IOutputBuilder outputBuilder, bool isMethodClass, bool leaveStreamOpen, bool emitNamespaceDeclaration)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(outputBuilder);

        using var sw = new StreamWriter(stream, s_defaultStreamWriterEncoding, DefaultStreamWriterBufferSize, leaveStreamOpen);
        sw.NewLine = "\n";

        if (_config.GenerateMultipleFiles)
        {
            if (outputBuilder is CSharpOutputBuilder csharpOutputBuilder)
            {
                if (!string.IsNullOrEmpty(_config.HeaderText))
                {
                    sw.WriteLine(_config.HeaderText);
                }

                if (!string.IsNullOrEmpty(_config.WithConditional))
                {
                    sw.Write("#if ");
                    sw.WriteLine(_config.WithConditional);
                    sw.WriteLine();
                }

                if (isMethodClass)
                {
                    var nonTestName = outputBuilder.IsTestOutput ? outputBuilder.Name.AsSpan()[..^5] : outputBuilder.Name;

                    if (_topLevelClassUsings.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(nonTestName, out var withUsings))
                    {
                        foreach (var withUsing in withUsings)
                        {
                            csharpOutputBuilder.AddUsingDirective(withUsing);
                        }
                    }

                    if (!outputBuilder.IsTestOutput && _config.GeneratedCodeAttributeMode == GeneratedCodeAttributeMode.Type)
                    {
                        csharpOutputBuilder.AddUsingDirective("System.CodeDom.Compiler");
                    }
                }

                var usingDirectives = new SortedSet<string>(csharpOutputBuilder.UsingDirectives, StringComparer.Ordinal);

                foreach (var staticUsingDirective in csharpOutputBuilder.StaticUsingDirectives)
                {
                    _ = usingDirectives.Add(staticUsingDirective);
                }

                if (usingDirectives.Count != 0)
                {
                    foreach (var usingDirective in usingDirectives)
                    {
                        sw.Write("using ");
                        sw.Write(usingDirective);
                        sw.WriteLine(';');
                    }

                    sw.WriteLine();
                }
            }
            else if (outputBuilder is XmlOutputBuilder xmlOutputBuilder)
            {
                sw.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>");
                sw.WriteLine("<bindings>");

                if (!string.IsNullOrEmpty(_config.HeaderText))
                {
                    sw.WriteLine("  <comment>");

                    foreach (var ln in _config.HeaderText.Split('\n'))
                    {
                        sw.Write("    ");
                        sw.WriteLine(ln);
                    }

                    sw.WriteLine("  </comment>");
                }
            }
        }

        if (outputBuilder is CSharpOutputBuilder csOutputBuilder)
        {
            if (csOutputBuilder.Contents.Any())
            {
                ForCSharp(csOutputBuilder);
            }
        }
        else if (outputBuilder is XmlOutputBuilder xmlOutputBuilder)
        {
            if (xmlOutputBuilder.Contents.Any())
            {
                ForXml(xmlOutputBuilder);
            }
        }

        void ForCSharp(CSharpOutputBuilder outputBuilder)
        {
            var indentationString = Config.GenerateFileScopedNamespaces ? "" : outputBuilder.IndentationString;
            var nonTestName = outputBuilder.IsTestOutput ? outputBuilder.Name.AsSpan()[..^5] : outputBuilder.Name;

            if (emitNamespaceDeclaration)
            {
                sw.Write("namespace ");
                sw.Write(GetNamespace(nonTestName));

                if (outputBuilder.IsTestOutput)
                {
                    sw.Write(".UnitTests");
                }

                if (Config.GenerateFileScopedNamespaces)
                {
                    sw.WriteLine(';');
                    sw.WriteLine();
                }
                else
                {
                    sw.WriteLine();
                    sw.WriteLine('{');
                }
            }
            else
            {
                sw.WriteLine();
            }

            if (isMethodClass)
            {
                var isTopLevelStruct = _topLevelStructNames.GetAlternateLookup<ReadOnlySpan<char>>().Contains(nonTestName) || (_config._withTypes.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(nonTestName, out var withType) && withType.Equals("struct", StringComparison.Ordinal));

                if (outputBuilder.IsTestOutput)
                {
                    sw.Write(indentationString);
                    sw.Write("/// <summary>Provides validation of the <see cref=\"");
                    sw.Write(nonTestName);
                    sw.Write("\" /> ");

                    if (isTopLevelStruct)
                    {
                        sw.Write("struct");
                    }
                    else
                    {
                        sw.Write("class");
                    }

                    sw.WriteLine(".</summary>");
                }

                if (!outputBuilder.IsTestOutput && _config.GeneratedCodeAttributeMode == GeneratedCodeAttributeMode.Type)
                {
                    sw.Write(indentationString);
                    sw.Write('[');
                    sw.Write(GeneratedCodeAttribute);
                    sw.WriteLine(']');
                }

                if (_topLevelClassAttributes.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(nonTestName, out var withAttributes))
                {
                    if (withAttributes.Count != 0)
                    {
                        foreach (var attribute in withAttributes)
                        {
                            if (outputBuilder.IsTestOutput && !attribute.StartsWith("SupportedOSPlatform(", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            sw.Write(indentationString);
                            sw.Write('[');
                            sw.Write(attribute);
                            sw.WriteLine(']');
                        }
                    }
                }

                sw.Write(indentationString);
                sw.Write(GetMethodClassAccessSpecifier(outputBuilder.Name).AsString());
                sw.Write(' ');

                if (outputBuilder.IsTestOutput || !isTopLevelStruct)
                {
                    sw.Write("static ");
                }

                if (!_config.GenerateUnsafeEvolution && ((_topLevelClassIsUnsafe.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(nonTestName, out var isUnsafe) && isUnsafe) || (outputBuilder.IsTestOutput && isTopLevelStruct)))
                {
                    sw.Write("unsafe ");
                }

                sw.Write("partial ");

                if (!outputBuilder.IsTestOutput && isTopLevelStruct)
                {
                    sw.Write("struct ");
                }
                else
                {
                    sw.Write("class ");
                }

                sw.Write(outputBuilder.Name is { Length: > 0 } topLevelClassName && IsLowercaseAsciiOnly(topLevelClassName) ? $"@{topLevelClassName}" : outputBuilder.Name);

                if (_topLevelClassHasGuidMember.TryGetValue(outputBuilder.Name, out var hasGuidMember) && hasGuidMember)
                {
                    sw.Write(" : INativeGuid");
                }

                sw.WriteLine();
                sw.Write(indentationString);
                sw.Write('{');

                if ((!outputBuilder.IsTestOutput && !isTopLevelStruct) || !string.IsNullOrEmpty(outputBuilder.Contents.First()))
                {
                    sw.WriteLine();
                }

                indentationString += outputBuilder.IndentationString;
            }

            foreach (var line in outputBuilder.Contents)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    sw.WriteLine();
                }
                else
                {
                    sw.Write(indentationString);
                    sw.WriteLine(line);
                }
            }

            if (isMethodClass)
            {
                indentationString = indentationString[..^outputBuilder.IndentationString.Length];

                sw.Write(indentationString);
                sw.WriteLine('}');
            }

            if (_config.GenerateMultipleFiles && !Config.GenerateFileScopedNamespaces)
            {
                sw.WriteLine('}');
            }

            if (_config.GenerateMultipleFiles && !string.IsNullOrEmpty(_config.WithConditional))
            {
                sw.WriteLine("#endif");
            }
        }

        void ForXml(XmlOutputBuilder outputBuilder)
        {
            const string Indent = "  ";
            var indentationString = Indent;

            if (emitNamespaceDeclaration)
            {
                sw.Write(indentationString);
                sw.Write("<namespace name=\"");
                sw.Write(GetNamespace(outputBuilder.Name));
                sw.WriteLine("\">");
            }

            indentationString += Indent;

            if (isMethodClass)
            {
                sw.Write(indentationString);
                sw.Write("<class name=\"");
                sw.Write(outputBuilder.Name);
                sw.Write("\" access=\"public\" static=\"true\"");

                if (!_config.GenerateUnsafeEvolution && _topLevelClassIsUnsafe.TryGetValue(outputBuilder.Name, out var isUnsafe) && isUnsafe)
                {
                    sw.Write(" unsafe=\"true\"");
                }

                sw.WriteLine('>');
                indentationString += Indent;
            }

            foreach (var line in outputBuilder.Contents)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    sw.WriteLine();
                }
                else
                {
                    sw.Write(indentationString);
                    sw.WriteLine(line);
                }
            }

            if (isMethodClass)
            {
                indentationString = indentationString[..^Indent.Length];
                sw.Write(indentationString);
                sw.WriteLine("</class>");
            }

            if (_config.GenerateMultipleFiles)
            {
                indentationString = indentationString[..^Indent.Length];
                sw.Write(indentationString);
                sw.WriteLine("</namespace>");
                sw.WriteLine("</bindings>");
            }
        }
    }

    private void Dispose(bool isDisposing)
    {
        Debug.Assert(_outputBuilder is null);

        if (_disposed)
        {
            return;
        }
        _disposed = true;

        if (isDisposing)
        {
            Close();
        }
        _index.Dispose();
    }

    private static string EscapeName(string name)
    {
        switch (name)
        {
            case "abstract":
            case "as":
            case "base":
            case "bool":
            case "break":
            case "byte":
            case "case":
            case "catch":
            case "char":
            case "checked":
            case "class":
            case "const":
            case "continue":
            case "decimal":
            case "default":
            case "delegate":
            case "do":
            case "double":
            case "else":
            case "enum":
            case "event":
            case "explicit":
            case "extern":
            case "false":
            case "finally":
            case "fixed":
            case "float":
            case "for":
            case "foreach":
            case "goto":
            case "if":
            case "implicit":
            case "in":
            case "int":
            case "interface":
            case "internal":
            case "is":
            case "lock":
            case "long":
            case "namespace":
            case "new":
            case "null":
            case "object":
            case "operator":
            case "out":
            case "override":
            case "params":
            case "private":
            case "protected":
            case "public":
            case "readonly":
            case "ref":
            case "return":
            case "sbyte":
            case "sealed":
            case "short":
            case "sizeof":
            case "stackalloc":
            case "static":
            case "string":
            case "struct":
            case "switch":
            case "this":
            case "throw":
            case "true":
            case "try":
            case "typeof":
            case "uint":
            case "ulong":
            case "unchecked":
            case "unsafe":
            case "ushort":
            case "using":
            case "using static":
            case "virtual":
            case "void":
            case "volatile":
            case "while":
            {
                return $"@{name}";
            }

            default:
            {
                return name;
            }
        }
    }

    private static bool IsLowercaseAsciiOnly(string name)
    {
        // A type name composed solely of lowercase ASCII letters (e.g. `clang`) is reserved by C# for
        // future contextual keywords and triggers CS8981. Escaping the declaration with `@` preserves
        // the name while silencing the warning.
        return (name.Length != 0) && !name.AsSpan().ContainsAnyExcept(s_lowercaseAsciiLetters);
    }

    // Strips a leading `@` that `GetRemappedCursorName` implicitly adds to a lowercase-only type name
    // (see `IsLowercaseAsciiOnly`). User-provided `--with-*`/`--without-*`/`--remap-*` keys never carry
    // that escape, so config lookups and opt-out comparisons must match against the un-escaped name;
    // native names can't contain `@`, so this only ever undoes our own escaping.
    private static ReadOnlySpan<char> StripNameEscape(ReadOnlySpan<char> name)
        => ((name.Length != 0) && (name[0] == '@')) ? name[1..] : name;

    private static string StripNameEscape(string name)
        => ((name.Length != 0) && (name[0] == '@')) ? name[1..] : name;

    private string EscapeAndStripMethodName(string name)
    {
        name = PrefixAndStrip(name, _config.MethodPrefixToStrip);
        return EscapeName(name);
    }

    private string EscapeAndStripEnumMemberName(string name, string enumTypeName, EnumDecl? enumDecl = null)
    {
        if ((enumDecl is not null) &&
            TryGetValueOrStar(_config.WithEnumMemberStrip, enumTypeName, _config._withoutEnumMemberStrip, out var mode))
        {
            // An explicit mode was configured for this enum (or via the `*` default) and fully determines
            // how the member is stripped, taking precedence over the legacy type-name/type-prefix behavior.
            switch (mode)
            {
                case "none":
                {
                    return EscapeName(name);
                }

                case "type-name":
                {
                    return StripEnumMemberTypeName(name, enumTypeName);
                }

                default:
                {
                    var (kind, text) = GetEnumMemberStrip(enumDecl, mode);

                    if (kind == EnumMemberStripKind.None)
                    {
                        return EscapeName(name);
                    }

                    var strippedName = (kind == EnumMemberStripKind.Suffix)
                        ? StripSuffix(name, text)
                        : PrefixAndStrip(name, text);

                    return GuardLeadingDigit(strippedName);
                }
            }
        }

        var typePrefixToStrip = _config.TypePrefixToStrip;

        if (Config.StripEnumMemberTypeName || (typePrefixToStrip.Length != 0))
        {
            // Strip the library-wide type prefix first (e.g. `abc_` from `abc_some_enum_key1`),
            // then optionally the enum type name itself, so both forms collapse to `key1`.
            var strippedName = PrefixAndStrip(name, typePrefixToStrip);

            if (Config.StripEnumMemberTypeName)
            {
                strippedName = PrefixAndStrip(strippedName, enumTypeName, trimChar: '_');
            }

            return GuardLeadingDigit(strippedName);
        }
        return EscapeName(name);
    }

    private static string StripEnumMemberTypeName(string name, string enumTypeName)
    {
        var strippedName = PrefixAndStrip(name, enumTypeName, trimChar: '_');
        return GuardLeadingDigit(strippedName);
    }

    private static string GuardLeadingDigit(string name)
    {
        // A leading digit is not a valid C# identifier start, so guard it with an underscore.
        if (name.Length > 0 && char.IsAsciiDigit(name[0]))
        {
            name = '_' + name;
        }
        return name;
    }

    private static string StripSuffix(string name, string suffix)
    {
        var nameSpan = name.AsSpan();
        if (nameSpan.EndsWith(suffix, StringComparison.Ordinal))
        {
            return nameSpan[..^suffix.Length].ToString();
        }
        return name;
    }

    // Resolves, and caches per enum, the prefix/suffix that should be stripped from the members of an enum
    // for the `common-prefix`, `common-suffix`, `prefix:<str>`, and `suffix:<str>` modes. The result is
    // all-or-nothing: `EnumMemberStripKind.None` is returned when no valid strip exists so the whole enum
    // keeps its original member names and stays internally consistent.
    private (EnumMemberStripKind Kind, string Text) GetEnumMemberStrip(EnumDecl enumDecl, string mode)
    {
        if (_enumMemberStrips.TryGetValue(enumDecl, out var cached))
        {
            return cached;
        }

        var result = ComputeEnumMemberStrip(enumDecl, mode);
        _enumMemberStrips.Add(enumDecl, result);
        return result;
    }

    private (EnumMemberStripKind Kind, string Text) ComputeEnumMemberStrip(EnumDecl enumDecl, string mode)
    {
        EnumMemberStripKind kind;
        string text;

        if (mode.StartsWith("prefix:", StringComparison.Ordinal))
        {
            kind = EnumMemberStripKind.Prefix;
            text = mode["prefix:".Length..];
        }
        else if (mode.StartsWith("suffix:", StringComparison.Ordinal))
        {
            kind = EnumMemberStripKind.Suffix;
            text = mode["suffix:".Length..];
        }
        else if (mode == "common-prefix")
        {
            kind = EnumMemberStripKind.Prefix;
            text = ComputeEnumMemberCommonAffix(enumDecl, suffix: false);
        }
        else if (mode == "common-suffix")
        {
            kind = EnumMemberStripKind.Suffix;
            text = ComputeEnumMemberCommonAffix(enumDecl, suffix: true);
        }
        else
        {
            AddDiagnostic(DiagnosticLevel.Warning, $"Unrecognized enum member strip mode '{mode}' for enum '{GetCursorName(enumDecl)}'.", enumDecl);
            return (EnumMemberStripKind.None, "");
        }

        if (text.Length == 0)
        {
            return (EnumMemberStripKind.None, "");
        }

        // Validate all-or-nothing: every member must remain a distinct, non-empty identifier after stripping.
        var strippedNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var enumerator in enumDecl.Enumerators)
        {
            var name = GetRemappedCursorName(enumerator);
            var strippedName = (kind == EnumMemberStripKind.Suffix) ? StripSuffix(name, text) : PrefixAndStrip(name, text);
            strippedName = GuardLeadingDigit(strippedName);

            if (strippedName.Length == 0)
            {
                AddDiagnostic(DiagnosticLevel.Info, $"Not stripping {(kind == EnumMemberStripKind.Suffix ? "suffix" : "prefix")} '{text}' from enum '{GetCursorName(enumDecl)}' because it would leave an empty member name.", enumDecl);
                return (EnumMemberStripKind.None, "");
            }

            if (!strippedNames.Add(strippedName))
            {
                AddDiagnostic(DiagnosticLevel.Info, $"Not stripping {(kind == EnumMemberStripKind.Suffix ? "suffix" : "prefix")} '{text}' from enum '{GetCursorName(enumDecl)}' because it would cause member name collisions.", enumDecl);
                return (EnumMemberStripKind.None, "");
            }
        }

        return (kind, text);
    }

    // Auto-detects the longest common prefix (or suffix) shared by an enum's member names, trimmed back to
    // the nearest `_` token boundary so a partial token is never cut. Returns "" when no valid affix exists
    // (fewer than two members, no shared characters, or no `_` boundary within the shared characters).
    private string ComputeEnumMemberCommonAffix(EnumDecl enumDecl, bool suffix)
    {
        var enumerators = enumDecl.Enumerators;

        // The longest common affix of a single name is the whole name, which is useless, so require at least two.
        if (enumerators.Count < 2)
        {
            return "";
        }

        var commonAffix = GetRemappedCursorName(enumerators[0]).AsSpan();

        for (var i = 1; i < enumerators.Count; i++)
        {
            var name = GetRemappedCursorName(enumerators[i]).AsSpan();
            var length = Math.Min(commonAffix.Length, name.Length);
            var matched = 0;

            while ((matched < length) && (suffix ? (commonAffix[^(matched + 1)] == name[^(matched + 1)]) : (commonAffix[matched] == name[matched])))
            {
                matched++;
            }

            commonAffix = suffix ? commonAffix[^matched..] : commonAffix[..matched];

            if (commonAffix.Length == 0)
            {
                return "";
            }
        }

        // Trim the affix back to the nearest `_` (inclusive) so we strip whole tokens only. Without this,
        // `abc_some_enum_key1`/`key2` would share the prefix `abc_some_enum_key` and strip to `1`/`2`.
        if (suffix)
        {
            var firstSeparator = commonAffix.IndexOf('_');
            return (firstSeparator < 0) ? "" : commonAffix[firstSeparator..].ToString();
        }
        else
        {
            var lastSeparator = commonAffix.LastIndexOf('_');
            return (lastSeparator < 0) ? "" : commonAffix[..(lastSeparator + 1)].ToString();
        }
    }

    private enum EnumMemberStripKind
    {
        None,
        Prefix,
        Suffix,
    }


    internal static string EscapeCharacter(char value) => value switch {
        '\0' => @"\0",
        '\\' => @"\\",
        '\r' => @"\r",
        '\n' => @"\n",
        '\t' => @"\t",
        '\'' => @"\'",
        _ => value.ToString(),
    };

    // We first replace already escaped characters with their raw counterpart
    // We then re-escape any raw characters. This ensures we don't end up with double escaped backslashes
    internal static string EscapeString(string value) => value.Replace(@"\0", "\0", StringComparison.Ordinal)
                                                              .Replace(@"\r", "\r", StringComparison.Ordinal)
                                                              .Replace(@"\n", "\n", StringComparison.Ordinal)
                                                              .Replace(@"\t", "\t", StringComparison.Ordinal)
                                                              .Replace(@"\""", "\"", StringComparison.Ordinal)
                                                              .Replace("\\", @"\\", StringComparison.Ordinal)
                                                              .Replace("\0", @"\0", StringComparison.Ordinal)
                                                              .Replace("\r", @"\r", StringComparison.Ordinal)
                                                              .Replace("\n", @"\n", StringComparison.Ordinal)
                                                              .Replace("\t", @"\t", StringComparison.Ordinal)
                                                              .Replace("\"", @"\""", StringComparison.Ordinal);

    private AccessSpecifier GetAccessSpecifier(NamedDecl namedDecl, bool matchStar)
    {
        if (!TryGetRemappedValue(namedDecl, _config._withAccessSpecifiers, _config._withoutAccessSpecifiers, out var accessSpecifier, matchStar) || (accessSpecifier == AccessSpecifier.None))
        {
            switch (namedDecl.Access)
            {
                case CX_CXXInvalidAccessSpecifier:
                {
                    // Top level declarations will have an invalid access specifier
                    accessSpecifier = AccessSpecifier.Public;
                    break;
                }

                case CX_CXXPublic:
                {
                    accessSpecifier = AccessSpecifier.Public;
                    break;
                }

                case CX_CXXProtected:
                {
                    accessSpecifier = AccessSpecifier.Protected;
                    break;
                }

                case CX_CXXPrivate:
                {
                    accessSpecifier = AccessSpecifier.Private;
                    break;
                }

                default:
                {
                    accessSpecifier = AccessSpecifier.Internal;
                    AddDiagnostic(DiagnosticLevel.Warning, $"Unknown access specifier: '{namedDecl.Access}'. Falling back to '{accessSpecifier}'.", namedDecl);
                    break;
                }
            }
        }

        return accessSpecifier;
    }

    private AccessSpecifier GetMethodClassAccessSpecifier(string name)
    {
        return TryGetValueOrStar(_config.WithAccessSpecifiers, name, _config._withoutAccessSpecifiers, out var accessSpecifier)
             ? accessSpecifier
             : AccessSpecifier.None;
    }

    private static string GetAnonymousName(Cursor cursor, string kind)
    {
        cursor.Location.GetFileLocation(out var file, out var line, out var column, out _);
        var fileName = Path.GetFileNameWithoutExtension(file.Name.ToString());
        return $"{AnonymousNamePrefix}{kind}_{fileName}_L{line}_C{column}";
    }

    private static bool IsAnonymousEnum(string name) => name.StartsWith(AnonymousEnumPrefix, StringComparison.Ordinal);

    private static bool IsAnonymousRecord(string name) => name.StartsWith(AnonymousRecordPrefix, StringComparison.Ordinal);

    private string GetArtificialFixedSizedBufferName(FieldDecl fieldDecl)
    {
        var name = GetRemappedCursorName(fieldDecl);
        return $"_{name}{AnonymousTypeKindTag}FixedBuffer";
    }

    private BitfieldDesc[] GetBitfieldDescs(RecordDecl recordDecl)
    {
        var bitfieldDescs = new List<BitfieldDesc>(recordDecl.Fields.Count);

        var backingFieldIndex = -1;
        var previousSize = 0L;
        var remainingBits = 0L;
        var currentBits = 0L;

        foreach (var fieldDecl in recordDecl.Fields)
        {
            if (!fieldDecl.IsBitField)
            {
                previousSize = 0;
                remainingBits = 0;
                continue;
            }

            if (fieldDecl.IsZeroLengthBitField)
            {
                // A zero-length bitfield (`int : 0;`) names no storage and only forces the next
                // bitfield into a fresh storage unit, so it emits no region and resets the run.
                previousSize = 0;
                remainingBits = 0;
                continue;
            }

            var type = fieldDecl.Type;
            var currentSize = type.Handle.SizeOf;

            if ((!_config.GenerateUnixTypes && (currentSize != previousSize)) || (fieldDecl.BitWidthValue > remainingBits))
            {
                backingFieldIndex++;
                currentBits = currentSize * 8;
                remainingBits = currentBits;
                previousSize = 0;

                var typeBacking = type;

                if (IsType<EnumType>(fieldDecl, type, out var enumType))
                {
                    typeBacking = enumType.Decl.IntegerType;
                }

                var bitfieldDesc = new BitfieldDesc {
                    TypeBacking = typeBacking,
                    Regions = [
                        new BitfieldRegion {
                            Name = GetRemappedCursorName(fieldDecl),
                            Offset = 0,
                            Length = fieldDecl.BitWidthValue
                        },
                    ]
                };
                bitfieldDescs.Add(bitfieldDesc);
            }
            else
            {
                var bitfieldDesc = bitfieldDescs[^1];

                if (_config.GenerateUnixTypes && (currentSize > previousSize))
                {
                    remainingBits += (currentSize - previousSize) * 8;
                    currentBits += (currentSize - previousSize) * 8;

                    var typeBacking = type;

                    if (IsType<EnumType>(fieldDecl, type, out var enumType))
                    {
                        typeBacking = enumType.Decl.IntegerType;
                    }

                    bitfieldDescs[^1] = new BitfieldDesc {
                        TypeBacking = typeBacking,
                        Regions = bitfieldDesc.Regions,
                    };
                }

                var bitfieldRegion = new BitfieldRegion {
                    Name = GetRemappedCursorName(fieldDecl),
                    Offset = currentBits - remainingBits,
                    Length = fieldDecl.BitWidthValue
                };
                bitfieldDesc.Regions.Add(bitfieldRegion);
            }

            remainingBits -= fieldDecl.BitWidthValue;
            previousSize = Math.Max(previousSize, currentSize);
        }

        return [.. bitfieldDescs];
    }

    private CallConv GetCallingConvention(Cursor? cursor, Cursor? context, Type type)
    {
        if (cursor is FunctionDecl functionDecl)
        {
            if (functionDecl.IsVariadic)
            {
                return CallConv.Cdecl;
            }

            if (_config.GenerateCallConvMemberFunction)
            {
                if ((cursor is CXXMethodDecl cxxMethodDecl) && cxxMethodDecl.IsInstance && (context is not null))
                {
                    return CallConv.MemberFunction;
                }
            }
        }

        if (cursor is NamedDecl namedDecl)
        {
            if (TryGetRemappedValue(namedDecl, _config._withCallConvs, _config._withoutCallConvs, out var callConv, matchStar: true))
            {
                if (Enum.TryParse<CallConv>(callConv, true, out var remappedCallingConvention))
                {
                    return remappedCallingConvention;
                }
                AddDiagnostic(DiagnosticLevel.Warning, $"Unsupported manually-specified calling convention: '{callConv}'. Determining convention from cursor.", cursor);
            }
        }

        var wasRemapped = false;
        return GetCallingConvention(cursor, context, type, ref wasRemapped);
    }

    private CallConv GetCallingConvention(Cursor? cursor, Cursor? context, Type type, ref bool wasRemapped)
    {
        var remappedName = GetRemappedTypeName(cursor, context, type, out _, ignoreTransparentStructsWhereRequired: false, skipUsing: true);

        // The '*' catch-all is applied per named declaration, but this lookup is type-keyed. A
        // function opted out via --without-callconv keeps its native convention, so suppress the
        // '*' fallback for it here as well; explicit type-name entries still win.
        var optedOutOfCallConvStar = (cursor is NamedDecl callConvNamedDecl) && HasRemapping(callConvNamedDecl, _config._withoutCallConvs);

        if (_config.WithCallConvs.TryGetValue(remappedName, out var callConv)
            || (!optedOutOfCallConvStar && _config.WithCallConvs.TryGetValue("*", out callConv)))
        {
            if (Enum.TryParse<CallConv>(callConv, true, out var remappedCallingConvention))
            {
                if (_config.GenerateCallConvMemberFunction)
                {
                    if ((cursor is CXXMethodDecl cxxMethodDecl) && cxxMethodDecl.IsInstance)
                    {
                        return CallConv.MemberFunction;
                    }
                }

                wasRemapped = true;
                return remappedCallingConvention;
            }
            AddDiagnostic(DiagnosticLevel.Warning, $"Unsupported manually-specified calling convention: '{callConv}'. Determining convention from cursor.", cursor);
        }

        if (IsType<AttributedType>(cursor, type, out var attributedType))
        {
            var callingConvention = GetCallingConvention(cursor, context, attributedType.ModifiedType, ref wasRemapped);

            if (wasRemapped)
            {
                return callingConvention;
            }

            switch (attributedType.AttrKind)
            {
                case CX_AttrKind_MSABI:
                case CX_AttrKind_SysVABI:
                {
                    return CallConv.Winapi;
                }

                case CX_AttrKind_CDecl:
                {
                    return CallConv.Cdecl;
                }

                case CX_AttrKind_FastCall:
                {
                    return CallConv.FastCall;
                }

                case CX_AttrKind_StdCall:
                {
                    return CallConv.StdCall;
                }

                case CX_AttrKind_ThisCall:
                {
                    return _config.GenerateCallConvMemberFunction ? CallConv.MemberFunction : CallConv.ThisCall;
                }

                case CX_AttrKind_AArch64VectorPcs:
                case CX_AttrKind_Pcs:
                case CX_AttrKind_PreserveAll:
                case CX_AttrKind_PreserveMost:
                case CX_AttrKind_RegCall:
                case CX_AttrKind_VectorCall:
                {
                    AddDiagnostic(DiagnosticLevel.Warning, $"Unsupported calling convention: '{attributedType.AttrKind}'.", cursor);
                    return callingConvention;
                }

                default:
                {
                    return callingConvention;
                }
            }
        }
        else if (IsType<FunctionType>(cursor, type, out var functionType))
        {
            var callingConv = functionType.CallConv;

            switch (callingConv)
            {
                case CXCallingConv_C:
                {
                    return ((cursor is CXXMethodDecl cxxMethodDecl) && cxxMethodDecl.IsInstance)
                         ? (_config.GenerateCallConvMemberFunction ? CallConv.MemberFunction : CallConv.ThisCall)
                         : CallConv.Cdecl;
                }

                case CXCallingConv_X86StdCall:
                {
                    return CallConv.StdCall;
                }

                case CXCallingConv_X86FastCall:
                {
                    return CallConv.FastCall;
                }

                case CXCallingConv_X86ThisCall:
                {
                    return _config.GenerateCallConvMemberFunction ? CallConv.MemberFunction : CallConv.ThisCall;
                }

                case CXCallingConv_Win64:
                {
                    return CallConv.Winapi;
                }

                default:
                {
                    const CallConv Name = CallConv.Winapi;
                    AddDiagnostic(DiagnosticLevel.Warning, $"Unsupported calling convention: '{callingConv}'. Falling back to '{Name}'.", cursor);
                    return Name;
                }
            }
        }
        else if (IsType<PointerType>(cursor, type, out var pointerType))
        {
            return GetCallingConvention(cursor, context, pointerType.PointeeType, ref wasRemapped);
        }
        else
        {
            AddDiagnostic(DiagnosticLevel.Warning, $"Unsupported type: '{type.TypeClass}'. Falling back to canonical type.", cursor);
            return GetCallingConvention(cursor, context, type.CanonicalType, ref wasRemapped);
        }
    }

    private unsafe ReadOnlySpan<byte> GetFileContents(CXTranslationUnit translationUnit, CXFile file)
    {
        if (!_fileContents.TryGetValue(file, out var fileContentsMetadata))
        {
            var fileContents = translationUnit.GetFileContents(file, out _);
            fileContentsMetadata = ((nuint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(fileContents)), (uint)fileContents.Length);
            _fileContents[file] = fileContentsMetadata;
        }

        return new ReadOnlySpan<byte>((byte*)fileContentsMetadata.Address, (int)fileContentsMetadata.Length);
    }

    private string GetSourceRangeContents(CXTranslationUnit translationUnit, CXSourceRange sourceRange)
    {
        sourceRange.Start.GetFileLocation(out var startFile, out _, out _, out var startOffset);
        sourceRange.End.GetFileLocation(out var endFile, out _, out _, out var endOffset);

        if (startFile != endFile)
        {
            return string.Empty;
        }

        var contents1 = GetFileContents(translationUnit, startFile);
        var contents = contents1.Slice(unchecked((int)startOffset), unchecked((int)(endOffset - startOffset)));
        return Encoding.UTF8.GetString(contents);
    }

    private bool HasSuppressGCTransition(Cursor? cursor)
        => (cursor is NamedDecl namedDecl) && HasRemapping(namedDecl, _config._withSuppressGCTransitions, _config._withoutSuppressGCTransitions, matchStar: true);

    private bool HasBaseField(CXXRecordDecl cxxRecordDecl)
    {
        var hasBaseField = false;

        foreach (var cxxBaseSpecifier in cxxRecordDecl.Bases)
        {
            var baseCxxRecordDecl = GetRecordDecl(cxxBaseSpecifier);

            if (HasField(baseCxxRecordDecl))
            {
                hasBaseField = true;
                break;
            }
        }

        return hasBaseField;
    }

    private bool HasField(RecordDecl recordDecl)
    {
        var hasField = recordDecl.Fields.Count > 0 || recordDecl.Decls.Any((decl) => (decl is RecordDecl nestedRecordDecl) && nestedRecordDecl.IsAnonymousStructOrUnion && HasField(nestedRecordDecl));

        if (!hasField && (recordDecl is CXXRecordDecl cxxRecordDecl))
        {
            hasField = HasBaseField(cxxRecordDecl);
        }

        return hasField;
    }

    private bool HasUnsafeMethod(CXXRecordDecl cxxRecordDecl)
    {
        var hasUnsafeMethod = cxxRecordDecl.Methods.Any((method) => method.IsUserProvided && IsUnsafe(method) && !IsExcluded(method));

        if (!hasUnsafeMethod)
        {
            foreach (var cxxBaseSpecifier in cxxRecordDecl.Bases)
            {
                var baseCxxRecordDecl = GetRecordDecl(cxxBaseSpecifier);

                if (HasUnsafeMethod(baseCxxRecordDecl))
                {
                    hasUnsafeMethod = true;
                    break;
                }
            }
        }

        return hasUnsafeMethod;
    }

    // Virtual inheritance introduces a shared base subobject that is laid out once in the most-derived object.
    // A class that carries a virtual base therefore has a different layout standalone than when it is itself
    // embedded as a base (the shared base moves to the most-derived object), and the shared base must not be
    // duplicated across the classes that inherit it. ClangSharp models every base as a by-value subobject of a
    // single generated type, which cannot represent that context-dependent layout, so records that inherit a
    // virtual base -- directly or indirectly -- cannot be laid out correctly. Detect them so the caller can
    // surface a diagnostic rather than silently emit a wrong layout.
    private bool HasVirtualBase(CXXRecordDecl cxxRecordDecl)
    {
        foreach (var cxxBaseSpecifier in cxxRecordDecl.Bases)
        {
            if (cxxBaseSpecifier.IsVirtual || HasVirtualBase(GetRecordDecl(cxxBaseSpecifier)))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasVtbl(CXXRecordDecl cxxRecordDecl, out bool hasBaseVtbl)
    {
        var hasVtbl = cxxRecordDecl.Methods.Any((method) => method.IsVirtual && (method.OverriddenMethods.Count == 0));
        hasBaseVtbl = false;

        if (!hasVtbl)
        {
            hasBaseVtbl = GetPrimaryVtblBase(cxxRecordDecl) is not null;
        }

        return hasVtbl;
    }

    // The primary base is the first direct base that is polymorphic. In both the Itanium and MSVC ABIs it
    // shares (and extends) the derived type's vtable pointer, so a vtbl-only primary base is flattened into
    // the derived type's single `lpVtbl`. A primary base that also carries data fields cannot be flattened
    // (the derived type would have to inline those fields), so it is emitted as a subobject instead and
    // this returns null. Every non-primary polymorphic base always occupies its own subobject.
    private CXXRecordDecl? GetPrimaryVtblBase(CXXRecordDecl cxxRecordDecl)
    {
        foreach (var cxxBaseSpecifier in cxxRecordDecl.Bases)
        {
            var baseCxxRecordDecl = GetRecordDecl(cxxBaseSpecifier);

            if (HasVtbl(baseCxxRecordDecl, out var baseHasBaseVtbl) || baseHasBaseVtbl)
            {
                return HasField(baseCxxRecordDecl) ? null : baseCxxRecordDecl;
            }
        }

        return null;
    }

    // Enumerates the base subobjects a record materializes as fields, in native layout order, together with
    // the record that directly declares each base specifier (its owner). A base is a subobject when it
    // carries its own fields or when it is a non-primary polymorphic base (its distinct vtable pointer
    // cannot be flattened into the derived type's single `lpVtbl`). The vtbl-only primary polymorphic base
    // is instead flattened into `lpVtbl`; its own non-primary polymorphic subobjects are carried onto the
    // derived type (nested multiple inheritance), so we recurse into it to collect them. The collected
    // subobjects are then ordered by clang's authoritative per-target offset so the emitted layout matches
    // the native one even when the ABI reorders bases (see below).
    private IEnumerable<(CXXBaseSpecifier Specifier, CXXRecordDecl Owner)> EnumerateBaseSubobjects(CXXRecordDecl cxxRecordDecl)
    {
        var entries = new List<(CXXBaseSpecifier Specifier, CXXRecordDecl Owner, long Offset)>();
        CollectBaseSubobjects(cxxRecordDecl, 0, entries);

        // Emit subobjects in native layout order rather than declaration order. The MSVC ABI promotes the
        // first polymorphic direct base to offset 0 (so it can share its vtable pointer), which can reorder a
        // non-polymorphic base declared before it. Ordering by clang's authoritative per-target base offset
        // keeps the generated sequential layout byte-compatible. OrderBy is stable, so bases at the same
        // offset (none, in practice) keep declaration order.
        foreach (var (specifier, owner, _) in entries.OrderBy((entry) => entry.Offset))
        {
            yield return (specifier, owner);
        }
    }

    private void CollectBaseSubobjects(CXXRecordDecl owningRecordDecl, long baseOffsetBits, List<(CXXBaseSpecifier Specifier, CXXRecordDecl Owner, long Offset)> entries)
    {
        var seenPrimaryVtblBase = false;

        foreach (var cxxBaseSpecifier in owningRecordDecl.Bases)
        {
            var baseCxxRecordDecl = GetRecordDecl(cxxBaseSpecifier);

            var isPolymorphic = HasVtbl(baseCxxRecordDecl, out var baseHasBaseVtbl) || baseHasBaseVtbl;
            var isPrimaryVtblBase = isPolymorphic && !seenPrimaryVtblBase;
            seenPrimaryVtblBase |= isPolymorphic;

            var hasField = HasField(baseCxxRecordDecl);

            var relativeOffset = clang.getOffsetOfBase(owningRecordDecl.Handle, cxxBaseSpecifier.Handle);
            var offset = (relativeOffset < 0) ? baseOffsetBits : (baseOffsetBits + relativeOffset);

            if (isPrimaryVtblBase && !hasField)
            {
                CollectBaseSubobjects(baseCxxRecordDecl, offset, entries);
            }
            else if (hasField || (isPolymorphic && !isPrimaryVtblBase))
            {
                entries.Add((cxxBaseSpecifier, owningRecordDecl, offset));
            }
        }
    }

    // Resolves the base subobject specifier through which a member declared on `parentRecordDecl` is reached
    // from `emittingRecordDecl`, considering carried subobjects (nested multiple inheritance) and not just
    // direct bases. Returns null when the member is reached through the flattened primary chain (i.e. not
    // through a distinct subobject field).
    private CXXBaseSpecifier? GetBaseSubobjectSpecifier(CXXRecordDecl emittingRecordDecl, RecordDecl parentRecordDecl)
        => EnumerateBaseSubobjects(emittingRecordDecl)
            .Where((entry) => entry.Specifier.Referenced == parentRecordDecl)
            .Select((entry) => entry.Specifier)
            .SingleOrDefault();

    // A record shares (and extends) the vtable pointer of its primary polymorphic base. When that base is
    // vtbl-only it is flattened into the record's own `lpVtbl`; when it also carries data fields it cannot be
    // flattened and is emitted as a subobject instead, so the shared vtable pointer physically lives inside
    // that subobject. This returns the access prefix used to reach the shared pointer in the latter case (for
    // example `Base.`, or `Base.Base.` for a deeper chain of field-bearing primary bases) and an empty string
    // when the record declares its own `lpVtbl` (no polymorphic base, or a flattened vtbl-only primary base).
    private string GetVtblPtrAccessPrefix(CXXRecordDecl cxxRecordDecl)
    {
        foreach (var cxxBaseSpecifier in cxxRecordDecl.Bases)
        {
            var baseCxxRecordDecl = GetRecordDecl(cxxBaseSpecifier);

            if (HasVtbl(baseCxxRecordDecl, out var baseHasBaseVtbl) || baseHasBaseVtbl)
            {
                if (!HasField(baseCxxRecordDecl))
                {
                    return "";
                }

                var baseFieldName = GetBaseSubobjectFieldName(cxxRecordDecl, cxxBaseSpecifier);
                return $"{baseFieldName}.{GetVtblPtrAccessPrefix(baseCxxRecordDecl)}";
            }
        }

        return "";
    }

    private bool NeedsReturnFixup(CXXMethodDecl cxxMethodDecl)
    {
        Debug.Assert(cxxMethodDecl != null);

        var needsReturnFixup = false;

        if (cxxMethodDecl.IsVirtual)
        {
            if (IsType<BuiltinType>(cxxMethodDecl, cxxMethodDecl.ReturnType))
            {
                // No fixup needed
            }
            else if (IsType<EnumType>(cxxMethodDecl, cxxMethodDecl.ReturnType))
            {
                // No fixup needed
            }
            else if (IsType<PointerType>(cxxMethodDecl, cxxMethodDecl.ReturnType))
            {
                // No fixup needed
            }
            else if (IsType<RecordType>(cxxMethodDecl, cxxMethodDecl.ReturnType))
            {
                needsReturnFixup = !_config.GenerateCallConvMemberFunction;
            }
            else
            {
                AddDiagnostic(DiagnosticLevel.Error, $"Unsupported return type for abstract method: '{cxxMethodDecl.ReturnType.TypeClass}'. Generated bindings may be incomplete.", cxxMethodDecl);
            }
        }

        return needsReturnFixup;
    }

    private static bool NeedsNewKeyword(string name)
    {
        return name.Equals("Equals", StringComparison.Ordinal)
            || name.Equals("GetHashCode", StringComparison.Ordinal)
            || name.Equals("GetType", StringComparison.Ordinal)
            || name.Equals("MemberwiseClone", StringComparison.Ordinal)
            || name.Equals("ReferenceEquals", StringComparison.Ordinal)
            || name.Equals("ToString", StringComparison.Ordinal);
    }

    private static bool NeedsNewKeyword(string name, IReadOnlyList<ParmVarDecl> parmVarDecls)
    {
        return (parmVarDecls.Count == 0) && (name.Equals("GetHashCode", StringComparison.Ordinal)
            || name.Equals("GetType", StringComparison.Ordinal)
            || name.Equals("MemberwiseClone", StringComparison.Ordinal)
            || name.Equals("ToString", StringComparison.Ordinal));
    }

    private void ParenthesizeStmt(Stmt stmt)
    {
        if (IsStmtAsWritten<ParenExpr>(stmt, out _))
        {
            Visit(stmt);
        }
        else
        {
            if (_stmtOutputBuilderUsers > 0)
            {
                Debug.Assert(_stmtOutputBuilder is not null);

                _stmtOutputBuilder.Write('(');
                _stmtOutputBuilder.BeginMarker("value");
                Visit(stmt);
                _stmtOutputBuilder.EndMarker("value");
                _stmtOutputBuilder.Write(')');
            }
            else
            {
                Debug.Assert(_outputBuilder is not null);

                _outputBuilder.BeginInnerValue();
                Visit(stmt);
                _outputBuilder.EndInnerValue();
            }
        }
    }

    /// <summary>
    /// Checks whether the specified name starts with a prefix, optionally trims a separator character following the prefix and returns the remainder.
    /// </summary>
    /// <param name="name">The name to strip.</param>
    /// <param name="prefix">The prefix to strip from <paramref name="name"/>.</param>
    /// <param name="trimChar">Additional separator that may follow <paramref name="prefix"/> which should also be trimmed away.</param>
    /// <returns>
    /// <paramref name="name"/> if it does not start with <paramref name="prefix"/>;
    /// otherwise,
    /// the remainder of <paramref name="name"/> after stripping <paramref name="prefix"/> and all immediate following occurences of <paramref name="trimChar"/> from it beginning.
    /// </returns>
    private static string PrefixAndStrip(string name, string prefix, char trimChar = '\0')
    {
        var nameSpan = name.AsSpan();
        if (nameSpan.StartsWith(prefix, StringComparison.Ordinal))
        {
            nameSpan = nameSpan[prefix.Length..];
            nameSpan = nameSpan.TrimStart(trimChar);
            return nameSpan.ToString();
        }
        return name;
    }

    private string PrefixAndStripMethodName(string name, uint overloadIndex)
    {
        name = PrefixAndStrip(name, _config.MethodPrefixToStrip);
        return $"_{name}{((overloadIndex != 0) ? overloadIndex.ToString(CultureInfo.InvariantCulture) : "")}";
    }

    // Strips the configured type prefix from an enum, struct, or union type name. The result is guarded so it
    // remains a valid C# identifier: an empty result (the name was exactly the prefix) keeps the original name,
    // and a leading digit is prefixed with an underscore. Collisions that result from stripping are the user's
    // responsibility and can be resolved with an explicit `--remap`.
    private string StripTypePrefix(string name)
    {
        var prefix = _config.TypePrefixToStrip;

        if (prefix.Length == 0)
        {
            return name;
        }

        var strippedName = PrefixAndStrip(name, prefix);

        if (strippedName.Length == 0)
        {
            return name;
        }

        if (char.IsAsciiDigit(strippedName[0]))
        {
            strippedName = '_' + strippedName;
        }
        return strippedName;
    }

    private void StartUsingOutputBuilder(string name, bool includeTestOutput = false)
    {
        var nameTests = $"{name}Tests";

        // Set the current namespace so subsequent type lookups add the right using
        _currentNamespace = GetNamespace(name);
        _currentClass = name;

        if (_outputBuilder != null)
        {
            Debug.Assert(_outputBuilderUsers >= 1);
            _outputBuilderUsers++;

            _outputBuilder.WriteDivider();

            if (includeTestOutput && !string.IsNullOrWhiteSpace(_config.TestOutputLocation))
            {
                if (_testOutputBuilder is null)
                {
                    if (!_outputBuilderFactory.TryGetOutputBuilder(nameTests, out var testOutputBuilder))
                    {
                        CreateTestOutputBuilder(name, nameTests);
                    }
                    else
                    {
                        _testOutputBuilder = (CSharpOutputBuilder)testOutputBuilder;
                    }
                }

                Debug.Assert(_testOutputBuilder is not null);
                _testOutputBuilder.NeedsNewline = true;
            }
            return;
        }

        Debug.Assert(_outputBuilderUsers == 0);

        if (!_outputBuilderFactory.TryGetOutputBuilder(name, out _outputBuilder))
        {
            _outputBuilder = _outputBuilderFactory.Create(name);

            if (includeTestOutput && !string.IsNullOrWhiteSpace(_config.TestOutputLocation))
            {
                CreateTestOutputBuilder(name, nameTests);
            }
        }
        else
        {
            _outputBuilder.WriteDivider();

            if (includeTestOutput && !string.IsNullOrWhiteSpace(_config.TestOutputLocation))
            {
                if (!_outputBuilderFactory.TryGetOutputBuilder(nameTests, out var testOutputBuilder))
                {
                    CreateTestOutputBuilder(name, nameTests);
                }
                else
                {
                    _testOutputBuilder = (CSharpOutputBuilder)testOutputBuilder;
                }

                Debug.Assert(_testOutputBuilder is not null);
                _testOutputBuilder.NeedsNewline = true;
            }
        }
        _outputBuilderUsers++;

        void CreateTestOutputBuilder(string name, string nameTests)
        {
            _testOutputBuilder = _outputBuilderFactory.CreateTests(nameTests);

            var isTopLevelStruct = _config.WithTypes.TryGetValue(StripNameEscape(name), out var withType) && withType.Equals("struct", StringComparison.Ordinal);

            if (!_topLevelClassNames.Contains(name) || isTopLevelStruct)
            {
                _testOutputBuilder.AddUsingDirective("System.Runtime.InteropServices");
            }

            if (_config.GenerateTestsNUnit)
            {
                _testOutputBuilder.AddUsingDirective("NUnit.Framework");
            }
            else if (_config.GenerateTestsXUnit)
            {
                _testOutputBuilder.AddUsingDirective("Xunit");
            }
        }
    }

    private void StopUsingOutputBuilder()
    {
        if (_outputBuilderUsers == 1)
        {
            _currentClass = null;
            _currentNamespace = null;
            _outputBuilder = null;
            _testOutputBuilder = null;
        }
        _outputBuilderUsers--;
    }

    private bool TryGetUuid(RecordDecl recordDecl, out Guid uuid)
    {
        if (TryGetRemappedValue(recordDecl, _config._withGuids, optOuts: null, out var guid))
        {
            uuid = guid;
            return true;
        }

        var uuidAttrs = recordDecl.Attrs.Where((attr) => attr.Kind == CX_AttrKind_Uuid).ToArray();

        if (uuidAttrs.Length == 0)
        {
            uuid = Guid.Empty;
            return false;
        }
        else if (uuidAttrs.Length != 1)
        {
            AddDiagnostic(DiagnosticLevel.Warning, $"Multiply uuid attributes for {recordDecl.Name}. Falling back to first attribute.", recordDecl);
        }

        var uuidAttr = uuidAttrs[0];
        var uuidAttrText = GetSourceRangeContents(recordDecl.TranslationUnit.Handle, uuidAttr.Extent);
        var uuidTextParts = uuidAttrText.Split(s_doubleQuoteSeparator, StringSplitOptions.RemoveEmptyEntries);

        if (uuidTextParts.Length < 2)
        {
            AddDiagnostic(DiagnosticLevel.Warning, $"Failed to parse uuid attr text '{uuidAttrText}'.", recordDecl);
            uuid = Guid.Empty;
            return false;
        }

        var uuidText = uuidTextParts[1];

        if (!Guid.TryParse(uuidText, out uuid))
        {
            AddDiagnostic(DiagnosticLevel.Warning, $"Failed to parse uuid attr text '{uuidAttrText}'. Extracted portion: '{uuidText}'.", recordDecl);
            return false;
        }
        return true;
    }

    private bool TryRemapOperatorName(ref string name, FunctionDecl functionDecl)
    {
        var numArgs = functionDecl.Parameters.Count;

        if (functionDecl.IsInstance)
        {
            numArgs++;
        }

        if (functionDecl is CXXConversionDecl)
        {
            var returnType = functionDecl.ReturnType;
            var pointerIndirectionLevel = 0;
            while (returnType is PointerType pointerType)
            {
                pointerIndirectionLevel++;
                returnType = pointerType.PointeeType;
            }
            var returnTypeName = GetRemappedTypeName(cursor: null, context: null, returnType, out _, skipUsing: true);

            name = pointerIndirectionLevel switch {
                0 => $"To{returnTypeName}",
                1 => $"To{returnTypeName}Pointer",
                2 => $"To{returnTypeName}PointerPointer",
                _ => $"To{returnTypeName}{string.Concat(Enumerable.Repeat("Pointer", pointerIndirectionLevel))}"
            };
            return true;
        }

        switch (name)
        {
            case "operator+":
            {
                name = (numArgs == 1) ? "Plus" : "Add";
                return true;
            }

            case "operator-":
            {
                name = (numArgs == 1) ? "Negate" : "Subtract";
                return true;
            }

            case "operator!":
            {
                name = "Not";
                return true;
            }

            case "operator~":
            {
                name = "OnesComplement";
                return true;
            }

            case "operator++":
            {
                name = "Increment";
                return true;
            }

            case "operator--":
            {
                name = "Decrement";
                return true;
            }

            case "operator*":
            {
                name = "Multiply";
                return true;
            }

            case "operator/":
            {
                name = "Divide";
                return true;
            }

            case "operator%":
            {
                name = "Modulus";
                return true;
            }

            case "operator&":
            {
                name = "And";
                return true;
            }

            case "operator|":
            {
                name = "Or";
                return true;
            }

            case "operator^":
            {
                name = "Xor";
                return true;
            }

            case "operator<<":
            {
                name = "LeftShift";
                return true;
            }

            case "operator>>":
            {
                name = "RightShift";
                return true;
            }

            case "operator==":
            {
                name = "Equals";
                return true;
            }

            case "operator!=":
            {
                name = "NotEquals";
                return true;
            }

            case "operator<":
            {
                name = "LessThan";
                return true;
            }

            case "operator>":
            {
                name = "GreaterThan";
                return true;
            }

            case "operator<=":
            {
                name = "LessThanOrEquals";
                return true;
            }

            case "operator>=":
            {
                name = "GreaterThanOrEquals";
                return true;
            }

            case "operator=":
            {
                // C# has no user-overloadable assignment operator, so a copy/move assignment
                // operator is projected as an `op_Assign` method (see dotnet/clangsharp#298).
                name = "op_Assign";
                return true;
            }

            // C++ compound-assignment operators have no friendly C# projection, so they are
            // emitted under their .NET metadata names, consistent with `operator=` above.

            case "operator+=":
            {
                name = "op_AdditionAssignment";
                return true;
            }

            case "operator-=":
            {
                name = "op_SubtractionAssignment";
                return true;
            }

            case "operator*=":
            {
                name = "op_MultiplicationAssignment";
                return true;
            }

            case "operator/=":
            {
                name = "op_DivisionAssignment";
                return true;
            }

            case "operator%=":
            {
                name = "op_ModulusAssignment";
                return true;
            }

            case "operator&=":
            {
                name = "op_BitwiseAndAssignment";
                return true;
            }

            case "operator|=":
            {
                name = "op_BitwiseOrAssignment";
                return true;
            }

            case "operator^=":
            {
                name = "op_ExclusiveOrAssignment";
                return true;
            }

            case "operator<<=":
            {
                name = "op_LeftShiftAssignment";
                return true;
            }

            case "operator>>=":
            {
                name = "op_RightShiftAssignment";
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    private bool IsLatestCompoundAssignmentOperator(FunctionDecl functionDecl, [NotNullWhen(true)] out string? operatorToken)
    {
        operatorToken = null;

        // C# 14 lets a compound-assignment operator be user-defined as an instance member with a
        // void return that mutates in place. The C++ operator can project onto it only when it
        // returns a pointer/reference to the declaring type and its body just returns `this`/`*this`,
        // which is then dropped (see https://github.com/dotnet/ClangSharp/issues/821).
        if (!_config.GenerateLatestCode || functionDecl is not CXXMethodDecl cxxMethodDecl || !cxxMethodDecl.IsInstance)
        {
            return false;
        }

        var parent = cxxMethodDecl.Parent;

        if (parent is null)
        {
            return false;
        }

        var name = GetCursorName(functionDecl);

        operatorToken = name switch {
            "operator+=" or "operator-=" or "operator*=" or "operator/=" or "operator%=" or
            "operator&=" or "operator|=" or "operator^=" or "operator<<=" or "operator>>=" => name["operator".Length..],
            _ => null,
        };

        if (operatorToken is null)
        {
            return false;
        }

        var returnType = functionDecl.ReturnType.CanonicalType;

        if (returnType is not (PointerType or ReferenceType) || (returnType.PointeeType.CanonicalType.AsCXXRecordDecl != parent))
        {
            operatorToken = null;
            return false;
        }

        if (functionDecl.Body is not CompoundStmt compoundStmt || compoundStmt.BodyBack is not ReturnStmt returnStmt)
        {
            operatorToken = null;
            return false;
        }

        var retValue = returnStmt.RetValue;

        if (retValue is null || !ReturnsThis(retValue))
        {
            operatorToken = null;
            return false;
        }

        return true;

        static bool ReturnsThis(Expr retValue)
        {
            var expr = retValue.IgnoreParenCasts;

            if (expr is UnaryOperator unaryOperator && (unaryOperator.Opcode == CXUnaryOperator_Deref))
            {
                expr = unaryOperator.SubExpr.IgnoreParenCasts;
            }

            return expr is CXXThisExpr;
        }
    }

    private void UncheckStmt(string targetTypeName, Stmt stmt)
    {
        Debug.Assert(_outputBuilder is not null);

        if (!_outputBuilder.IsUncheckedContext && IsUnchecked(targetTypeName, stmt))
        {
            _outputBuilder.BeginUnchecked();

            var needsCast = false;

            if (stmt.DeclContext is EnumDecl)
            {
                if (IsStmtAsWritten<IntegerLiteral>(stmt, out _, removeParens: true))
                {
                    needsCast = true;
                }
                else if (stmt is ImplicitCastExpr)
                {
                    needsCast = true;
                }
            }

            if (IsStmtAsWritten<UnaryExprOrTypeTraitExpr>(stmt, out var unaryExprOrTypeTraitExpr, removeParens: true) && ((CurrentContext.Cursor is VarDecl) || IsPrevContextDecl<VarDecl>(out _, out _)))
            {
                var argumentType = unaryExprOrTypeTraitExpr.TypeOfArgument;

                long alignment32 = -1;
                long alignment64 = -1;

                GetTypeSize(unaryExprOrTypeTraitExpr, argumentType, ref alignment32, ref alignment64, out var size32, out var size64);

                switch (unaryExprOrTypeTraitExpr.Kind)
                {
                    case CX_UETT_SizeOf:
                    {
                        needsCast |= size32 != size64;
                        break;
                    }

                    case CX_UETT_AlignOf:
                    case CX_UETT_PreferredAlignOf:
                    {
                        needsCast |= alignment32 != alignment64;
                        break;
                    }

                    default:
                    {
                        break;
                    }
                }
            }

            // Cast to output type if out of range of the corresponding 32-bit integer type
            if (IsPrevContextDecl<VarDecl>(out _, out _) && !IsStmtAsWritten<CastExpr>(stmt, out _, removeParens: true)
                && ((targetTypeName is "nuint" or "UIntPtr" && stmt.Handle.Evaluate.AsUnsigned > uint.MaxValue)
                    || (targetTypeName is "nint" or "IntPtr" && stmt.Handle.Evaluate.AsLongLong is < int.MinValue or > int.MaxValue)))
            {
                needsCast = true;
            }

            // A signed-negative value does not implicitly convert to an unsigned target in C#
            // (e.g. `uint x = -1`), so emit the explicit cast to the target type.
            if (IsPrevContextDecl<VarDecl>(out _, out _) && IsUnsigned(targetTypeName)
                && !IsStmtAsWritten<CastExpr>(stmt, out _, removeParens: true) && IsNegativeConstant(stmt))
            {
                needsCast = true;
            }

            if (needsCast)
            {
                _outputBuilder.BeginInnerValue();
                _outputBuilder.BeginInnerCast();
                _outputBuilder.WriteCastType(targetTypeName);
                _outputBuilder.EndInnerCast();
            }

            ParenthesizeStmt(stmt);

            if (needsCast)
            {
                _outputBuilder.EndInnerValue();
            }

            _outputBuilder.EndUnchecked();
        }
        else if (EnumConstantInitNeedsCast(targetTypeName, stmt))
        {
            _outputBuilder.BeginInnerValue();
            _outputBuilder.BeginInnerCast();
            _outputBuilder.WriteCastType(targetTypeName);
            _outputBuilder.EndInnerCast();

            ParenthesizeStmt(stmt);

            _outputBuilder.EndInnerValue();
        }
        else
        {
            VisitStmt(stmt);
        }
    }

    private static bool IsNegativeConstant(Stmt stmt)
    {
        var written = (stmt is Expr expr) ? GetExprAsWritten(expr, removeParens: true) : stmt;
        var evaluation = written.Handle.Evaluate;
        return (evaluation.Kind == CXEval_Int) && (evaluation.AsLongLong < 0);
    }

    private bool EnumConstantInitNeedsCast(string targetTypeName, Stmt stmt)
    {
        // A C# enum member initializer must be implicitly convertible to the enum's underlying
        // type. The generator forces most enums to `int`, so an unsigned initializer expression
        // (e.g. `1U << 22`) is not implicitly convertible and needs an explicit cast to the
        // underlying type to compile. Out-of-range values are handled by the unchecked path.

        if (stmt.DeclContext is not EnumDecl)
        {
            return false;
        }

        // Only cast the top-level initializer, not each nested subexpression, to avoid
        // recursing back into this path while visiting the parenthesized initializer.
        if (PreviousContext.Cursor is not EnumConstantDecl)
        {
            return false;
        }

        var expr = stmt as Expr;

        if (expr is ImplicitCastExpr implicitCastExpr)
        {
            expr = implicitCastExpr.SubExprAsWritten;
        }

        if (expr is null)
        {
            return false;
        }

        var sourceTypeName = GetRemappedTypeName(expr, context: null, expr.Type, out _);
        return IsUnsigned(sourceTypeName) && !IsUnsigned(targetTypeName);
    }

    private void Visit(Cursor cursor)
    {
        var currentContext = _context.AddLast((cursor, null));
        var currentStmtUsers = _stmtOutputBuilder is not null ? (int?)_stmtOutputBuilderUsers : null;

        if (cursor is Attr attr)
        {
            VisitAttr(attr);
        }
        else if (cursor is PreprocessedEntity preprocessedEntity)
        {
            if (!IsExcluded(preprocessedEntity))
            {
                VisitPreprocessedEntity(preprocessedEntity);
            }
        }
        else if (cursor is Decl decl)
        {
            VisitDecl(decl);
        }
        else if (cursor is Ref @ref)
        {
            VisitRef(@ref);
        }
        else if (cursor is Stmt stmt)
        {
            var targetTypeName = GetTargetTypeName(PreviousContext.Cursor, out _);

            if (!string.IsNullOrEmpty(targetTypeName))
            {
                UncheckStmt(targetTypeName, stmt);
            }
            else
            {
                VisitStmt(stmt);
            }
        }
        else
        {
            AddDiagnostic(DiagnosticLevel.Error, $"Unsupported cursor: '{cursor.CursorKindSpelling}'. Generated bindings may be incomplete.", cursor);
        }

        Debug.Assert(currentStmtUsers == (_stmtOutputBuilder is not null ? (int?)_stmtOutputBuilderUsers : null));
        Debug.Assert(_context.Last == currentContext);
        _context.RemoveLast();
    }

    private void Visit(IEnumerable<Cursor> cursors)
    {
        foreach (var cursor in cursors)
        {
            Visit(cursor);
        }
    }

    private void Visit(IEnumerable<Cursor> cursors, IEnumerable<Cursor> excludedCursors) => Visit(cursors.Except(excludedCursors));

    private static IEnumerable<Attr> GetAttributesFor(NamedDecl namedDecl)
    {
        var declAttrs = namedDecl.HasAttrs
            ? namedDecl.Attrs
            : Enumerable.Empty<Attr>();

        if (namedDecl is FieldDecl fieldDecl)
        {
            if (IsType<TypedefType>(fieldDecl, out var typedefType))
            {
                declAttrs = declAttrs.Concat(typedefType.Decl.Attrs);
            }
        }
        else if (namedDecl is RecordDecl recordDecl)
        {
            var typedefName = recordDecl.TypedefNameForAnonDecl;

            if ((typedefName is not null) && typedefName.HasAttrs)
            {
                declAttrs = declAttrs.Concat(typedefName.Attrs);
            }
        }

        return declAttrs;
    }

    private void WithAttributes(NamedDecl namedDecl, bool onlySupportedOSPlatform = false, bool isTestOutput = false, bool emitGeneratedCodeAttribute = false)
    {
        var outputBuilder = isTestOutput ? _testOutputBuilder : _outputBuilder;
        Debug.Assert(outputBuilder is not null);

        if (emitGeneratedCodeAttribute && !isTestOutput && !onlySupportedOSPlatform && _config.GeneratedCodeAttributeMode == GeneratedCodeAttributeMode.Type)
        {
            outputBuilder.WriteCustomAttribute(GeneratedCodeAttribute);
        }

        if (TryGetRemappedValue(namedDecl, _config._withAttributes, _config._withoutAttributes, out var attributes, matchStar: true))
        {
            foreach (var attribute in attributes.Where((a) => !onlySupportedOSPlatform || a.StartsWith("SupportedOSPlatform(", StringComparison.Ordinal)))
            {
                outputBuilder.WriteCustomAttribute(attribute);
            }
        }

        if (!isTestOutput)
        {
            var obsoleteEmitted = false;

            foreach (var attr in GetAttributesFor(namedDecl))
            {
                switch (attr.Kind)
                {
                    case CX_AttrKind_Aligned:
                    case CX_AttrKind_AlwaysInline:
                    case CX_AttrKind_DLLExport:
                    case CX_AttrKind_DLLImport:
                    {
                        // Nothing to handle
                        break;
                    }

                    case CX_AttrKind_Deprecated:
                    {
                        if (obsoleteEmitted)
                        {
                            break;
                        }

                        var attrText = GetSourceRangeContents(namedDecl.TranslationUnit.Handle, attr.Extent);
                        var message = GetDeprecatedMessage(attrText);

                        if (!string.IsNullOrEmpty(message))
                        {
                            outputBuilder.WriteCustomAttribute($"Obsolete(\"{message}\")");
                        }
                        else
                        {
                            outputBuilder.WriteCustomAttribute($"Obsolete");
                        }
                        obsoleteEmitted = true;
                        break;
                    }

                    case CX_AttrKind_Annotate:
                    {
                        var annotationText = EscapeString(attr.Spelling);
                        outputBuilder.WriteCustomAttribute($"""NativeAnnotation("{annotationText}")""");
                        break;
                    }

                    case CX_AttrKind_Format:
                    case CX_AttrKind_FormatArg:
                    case CX_AttrKind_MSNoVTable:
                    case CX_AttrKind_MSAllocator:
                    case CX_AttrKind_MaxFieldAlignment:
                    case CX_AttrKind_NoInline:
                    case CX_AttrKind_NoThrow:
                    case CX_AttrKind_SelectAny:
                    case CX_AttrKind_TypeVisibility:
                    case CX_AttrKind_Uuid:
                    {
                        // Nothing to handle
                        break;
                    }

                    default:
                    {
                        AddDiagnostic(DiagnosticLevel.Warning, $"Unsupported attribute: '{attr.KindSpelling}'. Generated bindings may be incomplete.", namedDecl);
                        break;
                    }
                }
            }
        }
    }

    private static string? GetDeprecatedMessage(string attrText)
    {
        // The attribute source looks like `deprecated("message")`, but C allows the message to be
        // written as adjacent string literals (e.g. `deprecated("part1" "part2")`), which the
        // compiler concatenates into a single value. Gather the contents of every literal and join
        // them so the emitted `Obsolete("...")` is a single, valid C# string.

        var builder = new StringBuilder();
        var hasLiteral = false;
        var index = 0;

        while (index < attrText.Length)
        {
            if (attrText[index] != '"')
            {
                index++;
                continue;
            }

            hasLiteral = true;
            index++;

            while ((index < attrText.Length) && (attrText[index] != '"'))
            {
                // Preserve escape sequences verbatim so an escaped quote isn't treated as the end
                // of the literal and the contents are emitted unchanged (as before).
                if ((attrText[index] == '\\') && ((index + 1) < attrText.Length))
                {
                    _ = builder.Append(attrText[index]);
                    index++;
                }

                _ = builder.Append(attrText[index]);
                index++;
            }

            index++;
        }

        return hasLiteral ? builder.ToString() : null;
    }

    private string GetLibraryPath(string remappedName)
    {
        return TryGetValueOrStar(_config.WithLibraryPaths, remappedName, _config._withoutLibraryPaths, out var libraryPath)
            ? libraryPath
            : _config.LibraryPath;
    }

    private string GetClass(string remappedName, bool disallowPrefixMatch = false)
    {
        if (!TryGetClass(remappedName, out var className, disallowPrefixMatch))
        {
            className = _config.DefaultClass;
            _ = _topLevelClassNames.Add(className);
            _ = _topLevelClassNames.Add($"{className}Tests");
        }
        return className;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Globalization", "CA1307:SpecifyStringComparison", Justification = "The single-character overload uses ordinal comparison.")]
    private bool TryGetClass(ReadOnlySpan<char> remappedName, [MaybeNullWhen(false)] out string className, bool disallowPrefixMatch = false)
    {
        remappedName = StripNameEscape(remappedName);

        var index = remappedName.IndexOf('*');

        if (index != -1)
        {
            remappedName = remappedName[..index];
        }

        if (_config._withClasses.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(remappedName, out className))
        {
            _ = _topLevelClassNames.Add(className);
            _ = _topLevelClassNames.Add($"{className}Tests");
            return true;
        }

        if (disallowPrefixMatch)
        {
            return false;
        }

        foreach (var withClass in _config._withClasses)
        {
            if (!withClass.Key.EndsWith('*'))
            {
                continue;
            }

            var prefix = withClass.Key.AsSpan()[..^1];

            if (remappedName.StartsWith(prefix, StringComparison.Ordinal))
            {
                className = withClass.Value;
                _ = _topLevelClassNames.Add(className);
                _ = _topLevelClassNames.Add($"{className}Tests");
                return true;
            }
        }
        return false;
    }

    private string GetNamespace(ReadOnlySpan<char> remappedName, NamedDecl? namedDecl = null)
    {
        if (!TryGetNamespace(remappedName, out var namespaceName))
        {
            if ((namedDecl is not null) && (namedDecl.Parent is TypeDecl parentTypeDecl))
            {
                var parentName = GetRemappedCursorName(parentTypeDecl);
                namespaceName = $"{GetNamespace(parentName, parentTypeDecl)}.{parentName}";
            }
            else
            {
                namespaceName = NeedsSystemSupportRegex().IsMatch(remappedName) ? "System" : _config.DefaultNamespace;
            }
        }
        return namespaceName;
    }

    private bool TryGetNamespace(ReadOnlySpan<char> remappedName, [MaybeNullWhen(false)] out string namespaceName)
    {
        remappedName = StripNameEscape(remappedName);

        var index = remappedName.IndexOf('*');

        if (index != -1)
        {
            remappedName = remappedName[..index];
        }

        return _config._withNamespaces.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(remappedName, out namespaceName);
    }

    private bool GetSetLastError(NamedDecl namedDecl) => HasRemapping(namedDecl, _config._withSetLastErrors, _config._withoutSetLastErrors, matchStar: true);

    private bool ShouldConstantFoldValue(NamedDecl namedDecl) => HasRemapping(namedDecl, _config._withConstantFoldedValues, _config._withoutConstantFoldedValues, matchStar: true);

    private bool HasRemapping(NamedDecl namedDecl, HashSet<string> entries, HashSet<string>? optOuts = null, bool matchStar = false)
    {
        var entriesLookup = entries.GetAlternateLookup<ReadOnlySpan<char>>();

        var qualifiedName = StripMacroPrefix(GetCursorQualifiedName(namedDecl));

        if (entriesLookup.Contains(qualifiedName))
        {
            return true;
        }

        var truncatedName = StripMacroPrefix(GetCursorQualifiedName(namedDecl, truncateParameters: true));

        if (entriesLookup.Contains(truncatedName))
        {
            return true;
        }

        var remappedName = StripNameEscape(StripMacroPrefix(GetRemappedCursorName(namedDecl)));

        if (entriesLookup.Contains(remappedName))
        {
            return true;
        }

        // No name form matched exactly. Unless the paired --without-* option opts this name back
        // out, fall back to the glob patterns (most-specific first) and then the bare '*' catch-all.

        if (!IsOptedOut(optOuts, qualifiedName, truncatedName, remappedName))
        {
            if (MatchesAnyGlob(GetGlobPatterns(entries), qualifiedName, truncatedName, remappedName))
            {
                return true;
            }

            if (matchStar && entriesLookup.Contains("*"))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the paired --without-* option opts a specific name back out of a '*' catch-all or a
    // glob opt-in, matched (exactly or by glob) against any of the name forms the --with-* lookups
    // consult.
    private bool IsOptedOut(HashSet<string>? optOuts, ReadOnlySpan<char> qualifiedName, ReadOnlySpan<char> truncatedName, ReadOnlySpan<char> remappedName)
    {
        if (optOuts is null || optOuts.Count == 0)
        {
            return false;
        }

        var optOutsLookup = optOuts.GetAlternateLookup<ReadOnlySpan<char>>();

        if (optOutsLookup.Contains(qualifiedName) || optOutsLookup.Contains(truncatedName) || optOutsLookup.Contains(remappedName))
        {
            return true;
        }

        return MatchesAnyGlob(GetGlobPatterns(optOuts), qualifiedName, truncatedName, remappedName);
    }

    // Single-name variant of the opt-out check, matched exactly or by glob.
    private bool IsOptedOut(HashSet<string>? optOuts, string name)
    {
        if (optOuts is null || optOuts.Count == 0)
        {
            return false;
        }

        return optOuts.Contains(name) || MatchesAnyGlob(GetGlobPatterns(optOuts), name);
    }

    private static ReadOnlySpan<char> StripMacroPrefix(string name)
    {
        var span = name.AsSpan();
        return span.StartsWith("ClangSharpMacro_", StringComparison.Ordinal) ? span["ClangSharpMacro_".Length..] : span;
    }

    // Single-name variant of the glob/'*' catch-all lookup used by callers that key off a plain
    // string name rather than a cursor. Precedence is exact match, then the most-specific glob,
    // then the bare '*' catch-all; a glob or the catch-all only applies when the paired --without-*
    // option doesn't opt the name back out.
    private bool TryGetValueOrStar<T>(IReadOnlyDictionary<string, T> map, string name, HashSet<string>? optOuts, [MaybeNullWhen(false)] out T value)
    {
        name = StripNameEscape(name);

        if (map.TryGetValue(name, out value))
        {
            return true;
        }

        if (!IsOptedOut(optOuts, name))
        {
            foreach (var entry in GetGlobEntries(map))
            {
                if (entry.Glob.IsMatch(name))
                {
                    value = entry.Value;
                    return true;
                }
            }

            if (map.TryGetValue("*", out value))
            {
                return true;
            }
        }

        value = default;
        return false;
    }

    private PInvokeGeneratorUnsafeModifier GetModifier(NamedDecl decl, bool includeUnion = false, PInvokeGeneratorUnsafeModifier defaultModifier = PInvokeGeneratorUnsafeModifier.None)
    {
        if (!_config.GenerateUnsafeEvolution)
        {
            return PInvokeGeneratorUnsafeModifier.None;
        }

        if (_config._withModifiers.Count == 0)
        {
            return defaultModifier;
        }

        if (TryGetExactModifier(decl, out var modifier))
        {
            return modifier;
        }

        if (includeUnion && decl.DeclContext is RecordDecl { IsUnion: true } union && TryGetExactModifier(union, out modifier))
        {
            return modifier;
        }

        var qualifiedName = StripMacroPrefix(GetCursorQualifiedName(decl));
        var truncatedName = StripMacroPrefix(GetCursorQualifiedName(decl, truncateParameters: true));
        var remappedName = StripNameEscape(StripMacroPrefix(GetRemappedCursorName(decl)));
        GlobEntry<PInvokeGeneratorUnsafeModifier> match = default;
        var hasMatch = false;

        foreach (var entry in GetGlobEntries(_config._withModifiers))
        {
            if (hasMatch && entry.Glob.LiteralLength < match.Glob.LiteralLength)
            {
                break;
            }

            if (!entry.Glob.IsMatch(qualifiedName) && !entry.Glob.IsMatch(truncatedName) && !entry.Glob.IsMatch(remappedName))
            {
                continue;
            }

            if (hasMatch && match.Value != entry.Value)
            {
                AddDiagnostic(DiagnosticLevel.Error, $"Conflicting modifier patterns '{match.Glob.Pattern}' and '{entry.Glob.Pattern}'.", decl);
                break;
            }

            if (!hasMatch)
            {
                match = entry;
                hasMatch = true;
            }
        }
        return hasMatch ? match.Value : _config._withModifiers.TryGetValue("*", out modifier) ? modifier : defaultModifier;
    }

    private bool TryGetExactModifier(NamedDecl decl, out PInvokeGeneratorUnsafeModifier modifier)
    {
        var qualifiedName = StripMacroPrefix(GetCursorQualifiedName(decl));
        var truncatedName = StripMacroPrefix(GetCursorQualifiedName(decl, truncateParameters: true));
        var remappedName = StripNameEscape(StripMacroPrefix(GetRemappedCursorName(decl)));
        var modifiers = _config._withModifiers.GetAlternateLookup<ReadOnlySpan<char>>();
        return modifiers.TryGetValue(qualifiedName, out modifier)
            || modifiers.TryGetValue(truncatedName, out modifier)
            || modifiers.TryGetValue(remappedName, out modifier);
    }

    private PInvokeGeneratorUnsafeModifier GetFieldModifier(FieldDecl fieldDecl)
    {
        if (!_config.GenerateUnsafeEvolution)
        {
            return PInvokeGeneratorUnsafeModifier.None;
        }

        var requiresModifier = fieldDecl.DeclContext is RecordDecl record && (record.IsUnion || _explicitSafetyRecords.Contains(record));
        return GetModifier(fieldDecl, includeUnion: requiresModifier, defaultModifier: requiresModifier ? PInvokeGeneratorUnsafeModifier.Unsafe : PInvokeGeneratorUnsafeModifier.None);
    }

    private bool TryGetRemappedValue<T>(NamedDecl namedDecl, Dictionary<string, T> remappings, HashSet<string>? optOuts, [MaybeNullWhen(false)] out T value, bool matchStar = false)
    {
        var remappingsLookup = remappings.GetAlternateLookup<ReadOnlySpan<char>>();

        var qualifiedName = StripMacroPrefix(GetCursorQualifiedName(namedDecl));

        if (remappingsLookup.TryGetValue(qualifiedName, out value))
        {
            return true;
        }

        var truncatedName = StripMacroPrefix(GetCursorQualifiedName(namedDecl, truncateParameters: true));

        if (remappingsLookup.TryGetValue(truncatedName, out value))
        {
            return true;
        }

        var remappedName = StripNameEscape(StripMacroPrefix(GetRemappedCursorName(namedDecl)));

        if (remappingsLookup.TryGetValue(remappedName, out value))
        {
            return true;
        }

        // No name form matched exactly. Unless the paired --without-* option opts this name back
        // out, fall back to the glob patterns (most-specific first) and then the bare '*' catch-all.

        if (!IsOptedOut(optOuts, qualifiedName, truncatedName, remappedName))
        {
            foreach (var entry in GetGlobEntries(remappings))
            {
                if (entry.Glob.IsMatch(qualifiedName) || entry.Glob.IsMatch(truncatedName) || entry.Glob.IsMatch(remappedName))
                {
                    value = entry.Value;
                    return true;
                }
            }

            if (matchStar && remappings.TryGetValue("*", out value))
            {
                return true;
            }
        }

        value = default;
        return false;
    }

    // A compiled glob pattern paired with the value it maps to for a --with-* value option.
    private readonly struct GlobEntry<T>(GlobPattern glob, T value)
    {
        public GlobPattern Glob { get; } = glob;
        public T Value { get; } = value;
    }

    // Builds (once per store) the glob entries for a value map, ordered most-specific first so the
    // first match in the callers wins. The bare '*' catch-all is intentionally excluded; it keeps
    // its own dedicated handling.
    private GlobEntry<T>[] GetGlobEntries<T>(IReadOnlyDictionary<string, T> map)
    {
        if (_globIndices.TryGetValue(map, out var cached))
        {
            return (GlobEntry<T>[])cached;
        }

        List<GlobEntry<T>>? entries = null;

        foreach (var (key, value) in map)
        {
            if (GlobPattern.IsGlob(key))
            {
                entries ??= [];
                entries.Add(new GlobEntry<T>(GlobPattern.Compile(key), value));
            }
        }

        // OrderByDescending is a stable sort, so equally specific patterns keep their registration
        // (insertion) order, which is a deterministic tie-break.
        GlobEntry<T>[] result = (entries is null) ? [] : [.. entries.OrderByDescending(static entry => entry.Glob.LiteralLength)];

        _globIndices.Add(map, result);
        return result;
    }

    // Builds (once per store) the glob patterns for a name set, ordered most-specific first.
    private GlobPattern[] GetGlobPatterns(IReadOnlyCollection<string> names)
    {
        if (_globIndices.TryGetValue(names, out var cached))
        {
            return (GlobPattern[])cached;
        }

        List<GlobPattern>? patterns = null;

        foreach (var name in names)
        {
            if (GlobPattern.IsGlob(name))
            {
                patterns ??= [];
                patterns.Add(GlobPattern.Compile(name));
            }
        }

        GlobPattern[] result = (patterns is null) ? [] : [.. patterns.OrderByDescending(static pattern => pattern.LiteralLength)];

        _globIndices.Add(names, result);
        return result;
    }

    // Whether a function name opts into being treated as a manual import, by exact match or glob.
    private bool IsWithManualImport(string name)
        => _config._withManualImports.Contains(name) || MatchesAnyGlob(GetGlobPatterns(_config._withManualImports), name);

    private static bool MatchesAnyGlob(GlobPattern[] globs, ReadOnlySpan<char> name)
    {
        foreach (var glob in globs)
        {
            if (glob.IsMatch(name))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesAnyGlob(GlobPattern[] globs, ReadOnlySpan<char> qualifiedName, ReadOnlySpan<char> truncatedName, ReadOnlySpan<char> remappedName)
    {
        foreach (var glob in globs)
        {
            if (glob.IsMatch(qualifiedName) || glob.IsMatch(truncatedName) || glob.IsMatch(remappedName))
            {
                return true;
            }
        }

        return false;
    }

    // Whether a name set (the include or exclude list) matches a declaration by its bare '*'
    // catch-all or by a glob, tested against the qualified, truncated, and unqualified name forms.
    // Exact matches are handled separately by the callers so they can emit precise diagnostics.
    private bool MatchesNameOrGlobOrStar(HashSet<string> names, string qualifiedName, string qualifiedNameWithoutParameters, string name)
    {
        if (names.Count == 0)
        {
            return false;
        }

        if (names.Contains("*"))
        {
            return true;
        }

        return MatchesAnyGlob(GetGlobPatterns(names), qualifiedName, qualifiedNameWithoutParameters, name);
    }

    private void WithTestAttribute()
    {
        if (_config.GenerateTestsNUnit)
        {
            Debug.Assert(_testOutputBuilder is not null);
            _testOutputBuilder.WriteIndentedLine("[Test]");
        }
        else if (_config.GenerateTestsXUnit)
        {
            Debug.Assert(_testOutputBuilder is not null);
            _testOutputBuilder.WriteIndentedLine("[Fact]");
        }
    }

    private void WithTestAssertEqual(string expected, string actual)
    {
        if (_config.GenerateTestsNUnit)
        {
            Debug.Assert(_testOutputBuilder is not null);

            _testOutputBuilder.WriteIndented("Assert.That");
            _testOutputBuilder.Write('(');
            _testOutputBuilder.Write(actual);
            _testOutputBuilder.Write(", Is.EqualTo(");
            _testOutputBuilder.Write(expected);
            _testOutputBuilder.Write("))");
            _testOutputBuilder.WriteSemicolon();
            _testOutputBuilder.WriteNewline();
        }
        else if (_config.GenerateTestsXUnit)
        {
            Debug.Assert(_testOutputBuilder is not null);

            _testOutputBuilder.WriteIndented("Assert.Equal");
            _testOutputBuilder.Write('(');
            _testOutputBuilder.Write(expected);
            _testOutputBuilder.Write(", ");
            _testOutputBuilder.Write(actual);
            _testOutputBuilder.Write(')');
            _testOutputBuilder.WriteSemicolon();
            _testOutputBuilder.WriteNewline();
        }
    }

    private void WithTestAssertTrue(string actual)
    {
        if (_config.GenerateTestsNUnit)
        {
            Debug.Assert(_testOutputBuilder is not null);

            _testOutputBuilder.WriteIndented("Assert.That");
            _testOutputBuilder.Write('(');
            _testOutputBuilder.Write(actual);
            _testOutputBuilder.Write(", Is.True)");
            _testOutputBuilder.WriteSemicolon();
            _testOutputBuilder.WriteNewline();
        }
        else if (_config.GenerateTestsXUnit)
        {
            Debug.Assert(_testOutputBuilder is not null);

            _testOutputBuilder.WriteIndented("Assert.True");
            _testOutputBuilder.Write('(');
            _testOutputBuilder.Write(actual);
            _testOutputBuilder.Write(')');
            _testOutputBuilder.WriteSemicolon();
            _testOutputBuilder.WriteNewline();
        }
    }

    private void WithType(NamedDecl namedDecl, ref string integerTypeName, ref string nativeTypeName, bool matchStar = true)
    {
        if (TryGetRemappedValue(namedDecl, _config._withTypes, _config._withoutTypes, out var type, matchStar))
        {
            if (string.IsNullOrWhiteSpace(nativeTypeName))
            {
                nativeTypeName = integerTypeName;
            }

            integerTypeName = type;

            if (IsNativeTypeNameEquivalent(nativeTypeName, type))
            {
                nativeTypeName = string.Empty;
            }
        }
    }

    private void WithUsings(NamedDecl namedDecl)
    {
        Debug.Assert(_outputBuilder is not null);

        if (TryGetRemappedValue(namedDecl, _config._withUsings, _config._withoutUsings, out var usings, matchStar: true))
        {
            foreach (var @using in usings)
            {
                _outputBuilder.EmitUsingDirective(@using);
            }
        }
    }

    private CSharpOutputBuilder StartCSharpCode()
    {
        if ((_outputBuilder == _testOutputBuilder) && (_testStmtOutputBuilder is null))
        {
            _testStmtOutputBuilder = _stmtOutputBuilder;
            _testStmtOutputBuilderUsers = _stmtOutputBuilderUsers;

            _stmtOutputBuilder = null;
            _stmtOutputBuilderUsers = 0;
        }

        if (_stmtOutputBuilder is null)
        {
            Debug.Assert(_outputBuilder is not null);
            _stmtOutputBuilder = _outputBuilder.BeginCSharpCode();
            _stmtOutputBuilderUsers = 1;
        }
        else
        {
            _stmtOutputBuilderUsers++;
        }

        return _stmtOutputBuilder;
    }

    private void StopCSharpCode()
    {
        _stmtOutputBuilderUsers--;
        if (_stmtOutputBuilderUsers <= 0)
        {
            Debug.Assert(_outputBuilder is not null);
            Debug.Assert(_stmtOutputBuilder is not null);

            _outputBuilder.EndCSharpCode(_stmtOutputBuilder);

            if (_testStmtOutputBuilder is not null)
            {
                _stmtOutputBuilder = _testStmtOutputBuilder;
                _stmtOutputBuilderUsers = _testStmtOutputBuilderUsers;

                _testStmtOutputBuilder = null;
                _testStmtOutputBuilderUsers = 0;
            }
            else
            {
                _stmtOutputBuilder = null;
            }
        }
    }

    private string GetPlaceholderMacroType()
    {
        const string Cxx11AutoType = "auto";
        const string GnuAutoType = "__auto_type";

        if (_config.Language is "c++")
        {
            if (string.IsNullOrEmpty(_config.LanguageStandard))
            {
                return Cxx11AutoType; // Nowadays, the default standard within clang will always be above c++11
            }

            var cxxStandard = ParseCxxStandard(_config.LanguageStandard);
            return (cxxStandard is not -1 and not 98 and >= 11) ? Cxx11AutoType : GnuAutoType;
        }
        else
        {
            return GnuAutoType;
        }
    }

    [GeneratedRegex(@"\b(?:Guid|IntPtr|UIntPtr)\b")]
    private static partial Regex NeedsSystemSupportRegex();

    private static int ParseCxxStandard(string standard)
    {
        const string CxxStandard = "c++";
        const string GnuxxStandard = "gnu++";

        return standard.StartsWith(CxxStandard, StringComparison.Ordinal) ? ParseCxxStandardVersion(standard.AsSpan()[CxxStandard.Length..])
             : standard.StartsWith(GnuxxStandard, StringComparison.Ordinal) ? ParseCxxStandardVersion(standard.AsSpan()[GnuxxStandard.Length..])
             : -1;
    }

    private static int ParseCxxStandardVersion(ReadOnlySpan<char> version)
    {
        // Maybe in the future we'll need to check for more c++ standard drafts, but atm this should work

        if (version.EndsWith("a") || version.EndsWith("b"))
        {
            if (int.TryParse(version[..^1], out var draftStd))
            {
                return draftStd * 10;
            }
        }
        else if (int.TryParse(version, out var std))
        {
            return std;
        }

        return -1;
    }
}
