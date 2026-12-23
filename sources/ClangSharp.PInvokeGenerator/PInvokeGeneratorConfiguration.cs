// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace ClangSharp;

public sealed class PInvokeGeneratorConfiguration
{
    private const string DefaultClassValue = "Methods";
    private const string DefaultLibraryPathValue = @"""""";
    private const string DefaultMethodPrefixToStripValue = "";
    private const string DefaultTypePrefixToStripValue = "";
    private const string DefaultTestOutputLocationValue = "";
    private const string DefaultWithConditionalValue = "";

    private readonly string _language;
    private readonly string _languageStandard;

    private readonly string _defaultNamespace;
    private readonly string _headerText;
    private readonly string _libraryPath;
    private readonly string _outputLocation;
    private readonly PInvokeGeneratorOutputMode _outputMode;
    private readonly string _defaultClass;
    private readonly string _methodPrefixToStrip;
    private readonly string _typePrefixToStrip;
    private readonly string _testOutputLocation;
    private readonly string _withConditional;

    internal readonly HashSet<string> _excludedNames;
    private readonly HashSet<string> _forceRemappedNames;
    internal readonly HashSet<string> _includedNames;
    private readonly HashSet<string> _nativeTypeNamesToStrip;
    internal readonly HashSet<string> _withManualImports;
    private readonly HashSet<string> _traversalNames;
    internal readonly HashSet<string> _withConstantFoldedValues;
    internal readonly HashSet<string> _withEqualityMembers;
    internal readonly HashSet<string> _withReadonlys;
    internal readonly HashSet<string> _withSetLastErrors;
    internal readonly HashSet<string> _withSuppressGCTransitions;

    // Companion opt-out sets that subtract specific names from a '*' catch-all for the paired
    // --with-* option (populated by the --without-* options).
    internal readonly HashSet<string> _withoutAccessSpecifiers;
    internal readonly HashSet<string> _withoutAttributes;
    internal readonly HashSet<string> _withoutCallConvs;
    internal readonly HashSet<string> _withoutConstantFoldedValues;
    internal readonly HashSet<string> _withoutEnumMemberStrip;
    internal readonly HashSet<string> _withoutEqualityMembers;
    internal readonly HashSet<string> _withoutLibraryPaths;
    internal readonly HashSet<string> _withoutReadonlys;
    internal readonly HashSet<string> _withoutSetLastErrors;
    internal readonly HashSet<string> _withoutSuppressGCTransitions;
    internal readonly HashSet<string> _withoutTypes;
    internal readonly HashSet<string> _withoutUsings;

    internal readonly Dictionary<string, string> _remappedNames;
    internal readonly Dictionary<string, string> _remappedTypeNames;
    internal readonly Dictionary<string, string> _remappedFieldNames;
    internal readonly Dictionary<string, AccessSpecifier> _withAccessSpecifiers;
    internal readonly Dictionary<string, IReadOnlyList<string>> _withAttributes;
    internal readonly Dictionary<string, IReadOnlyList<string>> _withBases;
    internal readonly Dictionary<string, string> _withCallConvs;
    internal readonly Dictionary<string, string> _withClasses;
    internal readonly Dictionary<string, string> _withEnumMemberStrip;
    internal readonly Dictionary<string, Guid> _withGuids;
    internal readonly Dictionary<string, string> _withLengths;
    private readonly Dictionary<string, string> _withLibraryPaths;
    internal readonly Dictionary<string, string> _withNamespaces;
    private readonly Dictionary<string, (string, PInvokeGeneratorTransparentStructKind)> _withTransparentStructs;
    internal readonly Dictionary<string, PInvokeGeneratorUnsafeModifier> _withModifiers;
    internal readonly Dictionary<string, string> _withTypes;
    internal readonly Dictionary<string, IReadOnlyList<string>> _withUsings;
    internal readonly Dictionary<string, string> _withPackings;

    private PInvokeGeneratorConfigurationOptions _options;

    public PInvokeGeneratorConfiguration(string language, string languageStandard, string defaultNamespace, string outputLocation, string? headerFile, PInvokeGeneratorOutputMode outputMode, PInvokeGeneratorConfigurationOptions options)
    {
        _language = language;
        _languageStandard = languageStandard;

        if (string.IsNullOrWhiteSpace(defaultNamespace))
        {
            throw new ArgumentNullException(nameof(defaultNamespace));
        }
        _defaultNamespace = defaultNamespace;

        if (string.IsNullOrWhiteSpace(outputLocation))
        {
            throw new ArgumentNullException(nameof(outputLocation));
        }
        _outputLocation = Path.GetFullPath(outputLocation);

        if (outputMode is not PInvokeGeneratorOutputMode.CSharp and not PInvokeGeneratorOutputMode.Xml)
        {
            throw new ArgumentOutOfRangeException(nameof(outputMode));
        }
        _outputMode = outputMode;

        _defaultClass = DefaultClassValue;
        _headerText = string.IsNullOrWhiteSpace(headerFile) ? string.Empty : File.ReadAllText(headerFile);
        _libraryPath = DefaultLibraryPathValue;
        _methodPrefixToStrip = DefaultMethodPrefixToStripValue;
        _typePrefixToStrip = DefaultTypePrefixToStripValue;
        _testOutputLocation = DefaultTestOutputLocationValue;
        _withConditional = DefaultWithConditionalValue;

        _excludedNames = new HashSet<string>(QualifiedNameComparer.Default);
        _forceRemappedNames = new HashSet<string>(QualifiedNameComparer.Default);
        _includedNames = new HashSet<string>(QualifiedNameComparer.Default);
        _nativeTypeNamesToStrip = new HashSet<string>(StringComparer.Ordinal);
        _withManualImports = new HashSet<string>(StringComparer.Ordinal);
        _traversalNames = new HashSet<string>(StringComparer.Ordinal);
        _withConstantFoldedValues = new HashSet<string>(QualifiedNameComparer.Default);
        _withEqualityMembers = new HashSet<string>(QualifiedNameComparer.Default);
        _withReadonlys = new HashSet<string>(QualifiedNameComparer.Default);
        _withSetLastErrors = new HashSet<string>(QualifiedNameComparer.Default);
        _withSuppressGCTransitions = new HashSet<string>(QualifiedNameComparer.Default);

        _withoutAccessSpecifiers = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutAttributes = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutCallConvs = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutConstantFoldedValues = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutEnumMemberStrip = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutEqualityMembers = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutLibraryPaths = new HashSet<string>(StringComparer.Ordinal);
        _withoutReadonlys = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutSetLastErrors = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutSuppressGCTransitions = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutTypes = new HashSet<string>(QualifiedNameComparer.Default);
        _withoutUsings = new HashSet<string>(QualifiedNameComparer.Default);

        _remappedNames = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _remappedTypeNames = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _remappedFieldNames = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _withAccessSpecifiers = new Dictionary<string, AccessSpecifier>(QualifiedNameComparer.Default);
        _withAttributes = new Dictionary<string, IReadOnlyList<string>>(QualifiedNameComparer.Default);
        _withBases = new Dictionary<string, IReadOnlyList<string>>(QualifiedNameComparer.Default);
        _withCallConvs = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _withClasses = new Dictionary<string, string>(StringComparer.Ordinal);
        _withEnumMemberStrip = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _withGuids = new Dictionary<string, Guid>(QualifiedNameComparer.Default);
        _withLengths = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _withLibraryPaths = new Dictionary<string, string>(StringComparer.Ordinal);
        _withNamespaces = new Dictionary<string, string>(StringComparer.Ordinal);
        _withTransparentStructs = new Dictionary<string, (string, PInvokeGeneratorTransparentStructKind)>(StringComparer.Ordinal);
        _withModifiers = new Dictionary<string, PInvokeGeneratorUnsafeModifier>(QualifiedNameComparer.Default);
        _withTypes = new Dictionary<string, string>(QualifiedNameComparer.Default);
        _withUsings = new Dictionary<string, IReadOnlyList<string>>(QualifiedNameComparer.Default);
        _withPackings = new Dictionary<string, string>(QualifiedNameComparer.Default);

        if ((outputMode == PInvokeGeneratorOutputMode.Xml) && (options & PInvokeGeneratorConfigurationOptions.GenerateMultipleFiles) == 0 && ((options & PInvokeGeneratorConfigurationOptions.GenerateTestsNUnit) != 0 || (options & PInvokeGeneratorConfigurationOptions.GenerateTestsXUnit) != 0))
        {
            // we can't mix XML and C#! we're in XML mode, not generating multiple files, and generating tests; fail
            throw new ArgumentException("Can't generate tests in XML mode without multiple files.", nameof(options));
        }
        else if ((options & PInvokeGeneratorConfigurationOptions.GenerateCompatibleCode) != 0 && (options & PInvokeGeneratorConfigurationOptions.GeneratePreviewCode) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }
        else if ((options & PInvokeGeneratorConfigurationOptions.GenerateCompatibleCode) != 0 && (options & PInvokeGeneratorConfigurationOptions.GenerateLatestCode) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }
        else if ((options & PInvokeGeneratorConfigurationOptions.GenerateLatestCode) != 0 && (options & PInvokeGeneratorConfigurationOptions.GeneratePreviewCode) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }
        else if ((options & PInvokeGeneratorConfigurationOptions.GenerateMultipleFiles) == 0 && Directory.Exists(_outputLocation))
        {
            // In single-file mode the output location is treated as a file path; pointing it at an
            // existing directory otherwise surfaces as a confusing UnauthorizedAccessException (or a
            // DirectoryNotFoundException with a trailing separator) when the stream is opened.
            throw new ArgumentException($"The output location '{_outputLocation}' is an existing directory, but single-file output was requested. Specify a file path for the output location, or pass '--config multi-file' to generate multiple files into the directory.", nameof(outputLocation));
        }
        else if ((options & PInvokeGeneratorConfigurationOptions.GenerateMultipleFiles) != 0 && File.Exists(_outputLocation))
        {
            // In multi-file mode the output location is treated as a directory that each file is
            // written into; pointing it at an existing file otherwise fails when that directory is
            // created.
            throw new ArgumentException($"The output location '{_outputLocation}' is an existing file, but multi-file output was requested. Specify a directory path for the output location, or remove '--config multi-file' to generate a single file.", nameof(outputLocation));
        }

        if ((options & PInvokeGeneratorConfigurationOptions.GeneratePreviewCode) != 0)
        {
            // While users shouldn't have passed it in like this, we can simplify
            // our own downstream checks be having preview also opt into "latest".
            options |= PInvokeGeneratorConfigurationOptions.GenerateLatestCode;
        }

        if ((options & PInvokeGeneratorConfigurationOptions.GenerateUnsafeEvolution) != 0 && (options & PInvokeGeneratorConfigurationOptions.ExcludeUnsafeEvolution) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }

        if ((options & PInvokeGeneratorConfigurationOptions.GenerateUnsafeEvolution) != 0 && (options & (PInvokeGeneratorConfigurationOptions.GenerateLatestCode | PInvokeGeneratorConfigurationOptions.GeneratePreviewCode)) == 0)
        {
            throw new ArgumentException("Unsafe evolution requires latest or preview code generation.", nameof(options));
        }
        _options = options;

        if ((_options & PInvokeGeneratorConfigurationOptions.NoDefaultRemappings) == 0)
        {
            if (!ExcludeNIntCodegen)
            {
                _remappedNames.Add("intptr_t", "nint");
                _remappedNames.Add("ptrdiff_t", "nint");
                _remappedNames.Add("size_t", "nuint");
                _remappedNames.Add("ssize_t", "nint");
                _remappedNames.Add("uintptr_t", "nuint");

                if (!GenerateUnixTypes)
                {
                    _remappedNames.Add("INT_PTR", "nint");
                    _remappedNames.Add("LONG_PTR", "nint");
                    _remappedNames.Add("SSIZE_T", "nint");
                    _remappedNames.Add("DWORD_PTR", "nuint");
                    _remappedNames.Add("SIZE_T", "nuint");
                    _remappedNames.Add("UINT_PTR", "nuint");
                    _remappedNames.Add("ULONG_PTR", "nuint");
                }
            }
            else
            {
                _remappedNames.Add("intptr_t", "IntPtr");
                _remappedNames.Add("ptrdiff_t", "IntPtr");
                _remappedNames.Add("size_t", "UIntPtr");
                _remappedNames.Add("ssize_t", "IntPtr");
                _remappedNames.Add("uintptr_t", "UIntPtr");

                if (!GenerateUnixTypes)
                {
                    _remappedNames.Add("INT_PTR", "IntPtr");
                    _remappedNames.Add("LONG_PTR", "IntPtr");
                    _remappedNames.Add("SSIZE_T", "IntPtr");
                    _remappedNames.Add("DWORD_PTR", "UIntPtr");
                    _remappedNames.Add("SIZE_T", "UIntPtr");
                    _remappedNames.Add("UINT_PTR", "UIntPtr");
                    _remappedNames.Add("ULONG_PTR", "UIntPtr");
                }
            }

            // The exact-width stdint types are architecture-independent and have a
            // guaranteed width with no padding bits. However, the underlying typedef
            // is allowed to resolve to any integer type of the same width, such as
            // `unsigned long` on Unix which would otherwise decay to `nuint`. Remap
            // them to the corresponding fixed-width type so they stay consistent.

            _remappedNames.Add("int8_t", "sbyte");
            _remappedNames.Add("int16_t", "short");
            _remappedNames.Add("int32_t", "int");
            _remappedNames.Add("int64_t", "long");
            _remappedNames.Add("uint8_t", "byte");
            _remappedNames.Add("uint16_t", "ushort");
            _remappedNames.Add("uint32_t", "uint");
            _remappedNames.Add("uint64_t", "ulong");

            if (!GenerateUnixTypes)
            {
                // _GUID is the tag of the Windows GUID struct and matches the layout
                // of System.Guid, so map it directly rather than emitting a copy.
                _remappedNames.Add("_GUID", "Guid");
            }
        }
    }

    [AllowNull]
    public string DefaultClass
    {
        get
        {
            return _defaultClass;
        }

        init
        {
            _defaultClass = string.IsNullOrWhiteSpace(value) ? DefaultClassValue : value;
        }
    }

    public bool DontUseUsingStaticsForEnums => (_options & PInvokeGeneratorConfigurationOptions.DontUseUsingStaticsForEnums) != 0;

    public bool ExcludeAnonymousFieldHelpers => (_options & PInvokeGeneratorConfigurationOptions.ExcludeAnonymousFieldHelpers) != 0;

    public bool ExcludeComProxies => (_options & PInvokeGeneratorConfigurationOptions.ExcludeComProxies) != 0;

    public bool ExcludeEmptyRecords => (_options & PInvokeGeneratorConfigurationOptions.ExcludeEmptyRecords) != 0;

    public bool ExcludeEnumOperators => (_options & PInvokeGeneratorConfigurationOptions.ExcludeEnumOperators) != 0;

    public bool ExcludeFnptrCodegen
    {
        get
        {
            return GenerateCompatibleCode || (_options & PInvokeGeneratorConfigurationOptions.ExcludeFnptrCodegen) != 0;
        }

        set
        {
            if (value)
            {
                _options |= PInvokeGeneratorConfigurationOptions.ExcludeFnptrCodegen;
            }
            else
            {
                _options &= ~PInvokeGeneratorConfigurationOptions.ExcludeFnptrCodegen;
            }
        }
    }

    public bool ExcludeFunctionsWithBody => (_options & PInvokeGeneratorConfigurationOptions.ExcludeFunctionsWithBody) != 0;

    [AllowNull]
    public IReadOnlyCollection<string> ExcludedNames
    {
        get
        {
            return _excludedNames;
        }

        init
        {
            AddRange(_excludedNames, value);
        }
    }

    public bool ExcludeNIntCodegen => GenerateCompatibleCode || (_options & PInvokeGeneratorConfigurationOptions.ExcludeNIntCodegen) != 0;

    public bool GenerateAggressiveInlining => (_options & PInvokeGeneratorConfigurationOptions.GenerateAggressiveInlining) != 0;

    public bool GenerateCallConvMemberFunction => (_options & PInvokeGeneratorConfigurationOptions.GenerateCallConvMemberFunction) != 0;

    public bool GenerateCompatibleCode => (_options & PInvokeGeneratorConfigurationOptions.GenerateCompatibleCode) != 0;

    public bool GenerateCppAttributes => (_options & PInvokeGeneratorConfigurationOptions.GenerateCppAttributes) != 0;

    public bool GenerateDisableRuntimeMarshalling => (_options & PInvokeGeneratorConfigurationOptions.GenerateDisableRuntimeMarshalling) != 0;

    public bool GenerateDocIncludes => (_options & PInvokeGeneratorConfigurationOptions.GenerateDocIncludes) != 0;

    public bool GenerateExplicitVtbls => (_options & PInvokeGeneratorConfigurationOptions.GenerateExplicitVtbls) != 0;

    public bool GenerateFileScopedNamespaces => (_options & PInvokeGeneratorConfigurationOptions.GenerateFileScopedNamespaces) != 0;

    public bool GenerateFixedBufferIndexerOverloads => (_options & PInvokeGeneratorConfigurationOptions.GenerateFixedBufferIndexerOverloads) != 0;

    public GeneratedCodeAttributeMode GeneratedCodeAttributeMode
    {
        get
        {
            if ((_options & PInvokeGeneratorConfigurationOptions.ExcludeGeneratedCodeAttribute) != 0)
            {
                return GeneratedCodeAttributeMode.None;
            }

            if ((_options & PInvokeGeneratorConfigurationOptions.GenerateGeneratedCodeAttributeAsType) != 0)
            {
                return GeneratedCodeAttributeMode.Type;
            }

            return GeneratedCodeAttributeMode.Assembly;
        }
    }

    public bool GenerateGenericPointerWrapper => (_options & PInvokeGeneratorConfigurationOptions.GenerateGenericPointerWrapper) != 0;

    public bool GenerateExternVariables => (_options & PInvokeGeneratorConfigurationOptions.GenerateExternVariables) != 0;

    public bool GenerateGuidMember => (_options & PInvokeGeneratorConfigurationOptions.GenerateGuidMember) != 0;

    public bool GenerateHelperTypes => (_options & PInvokeGeneratorConfigurationOptions.GenerateHelperTypes) != 0;

    public bool GenerateUnsafeEvolution => (_options & PInvokeGeneratorConfigurationOptions.ExcludeUnsafeEvolution) == 0
        && (_options & (PInvokeGeneratorConfigurationOptions.GenerateUnsafeEvolution | PInvokeGeneratorConfigurationOptions.GeneratePreviewCode)) != 0;

    public bool GenerateLatestCode => (_options & PInvokeGeneratorConfigurationOptions.GenerateLatestCode) != 0;

    public bool GenerateMacroBindings => (_options & PInvokeGeneratorConfigurationOptions.GenerateMacroBindings) != 0;

    public bool GenerateMarkerInterfaces => (_options & PInvokeGeneratorConfigurationOptions.GenerateMarkerInterfaces) != 0;

    public bool GenerateMultipleFiles => (_options & PInvokeGeneratorConfigurationOptions.GenerateMultipleFiles) != 0;

    public bool GenerateNativeAlignmentAttribute => (_options & PInvokeGeneratorConfigurationOptions.GenerateNativeAlignmentAttribute) != 0;

    public bool GenerateNativeBitfieldAttribute => (_options & PInvokeGeneratorConfigurationOptions.GenerateNativeBitfieldAttribute) != 0;

    public bool GenerateNativeInheritanceAttribute => (_options & PInvokeGeneratorConfigurationOptions.GenerateNativeInheritanceAttribute) != 0;

    public bool GenerateObjectiveCBindings => (_options & PInvokeGeneratorConfigurationOptions.GenerateObjectiveCBindings) != 0;

    public bool GeneratePreviewCode => (_options & PInvokeGeneratorConfigurationOptions.GeneratePreviewCode) != 0;

    public bool GenerateSetsLastSystemErrorAttribute => (_options & PInvokeGeneratorConfigurationOptions.GenerateSetsLastSystemErrorAttribute) != 0;

    public bool GenerateSourceLocationAttribute => (_options & PInvokeGeneratorConfigurationOptions.GenerateSourceLocationAttribute) != 0;

    public bool GenerateTemplateBindings => (_options & PInvokeGeneratorConfigurationOptions.GenerateTemplateBindings) != 0;

    public bool GenerateTestsNUnit => (_options & PInvokeGeneratorConfigurationOptions.GenerateTestsNUnit) != 0;

    public bool GenerateTestsXUnit => (_options & PInvokeGeneratorConfigurationOptions.GenerateTestsXUnit) != 0;

    public bool GenerateTrimmableVtbls => (_options & PInvokeGeneratorConfigurationOptions.GenerateTrimmableVtbls) != 0;

    public bool GenerateUnixTypes => (_options & PInvokeGeneratorConfigurationOptions.GenerateUnixTypes) != 0;

    public bool GenerateUnmanagedConstants => (_options & PInvokeGeneratorConfigurationOptions.GenerateUnmanagedConstants) != 0;

    public bool GenerateVtblIndexAttribute => (_options & PInvokeGeneratorConfigurationOptions.GenerateVtblIndexAttribute) != 0;

    public bool StripEnumMemberTypeName => (_options & PInvokeGeneratorConfigurationOptions.StripEnumMemberTypeName) != 0;

    public bool DontUseUsingStaticsForGuidMember => (_options & PInvokeGeneratorConfigurationOptions.DontUseUsingStaticsForGuidMember) != 0;

    public string HeaderText => _headerText;

    [AllowNull]
    public IReadOnlyCollection<string> IncludedNames
    {
        get
        {
            return _includedNames;
        }

        init
        {
            AddRange(_includedNames, value);
        }
    }

    [AllowNull]
    public string LibraryPath
    {
        get
        {
            return _libraryPath;
        }

        init
        {
            _libraryPath = string.IsNullOrWhiteSpace(value) ? DefaultLibraryPathValue : $@"""{value}""";
        }
    }

    public bool LogExclusions => (_options & PInvokeGeneratorConfigurationOptions.LogExclusions) != 0;

    public bool LogPotentialTypedefRemappings => (_options & PInvokeGeneratorConfigurationOptions.LogPotentialTypedefRemappings) != 0;

    public bool LogVisitedFiles => (_options & PInvokeGeneratorConfigurationOptions.LogVisitedFiles) != 0;

    [AllowNull]
    public string MethodPrefixToStrip
    {
        get
        {
            return _methodPrefixToStrip;
        }

        init
        {
            _methodPrefixToStrip = string.IsNullOrWhiteSpace(value) ? DefaultMethodPrefixToStripValue : value;
        }
    }

    [AllowNull]
    public string TypePrefixToStrip
    {
        get
        {
            return _typePrefixToStrip;
        }

        init
        {
            _typePrefixToStrip = string.IsNullOrWhiteSpace(value) ? DefaultTypePrefixToStripValue : value;
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> NativeTypeNamesToStrip
    {
        get
        {
            return _nativeTypeNamesToStrip;
        }

        init
        {
            AddRange(_nativeTypeNamesToStrip, value, StringExtensions.NormalizePath);
            AddRange(_nativeTypeNamesToStrip, value, StringExtensions.NormalizeFullPath);
        }
    }

    public string DefaultNamespace => _defaultNamespace;

    public PInvokeGeneratorOutputMode OutputMode => _outputMode;

    public string OutputLocation => _outputLocation;

    public string Language => _language;

    public string LanguageStandard => _languageStandard;

    [AllowNull]
    public IReadOnlyDictionary<string, string> RemappedNames
    {
        get
        {
            return _remappedNames;
        }

        init
        {
            AddRange(_forceRemappedNames, value, ValueStartsWithAt);
            AddRange(_remappedNames, value, RemoveAtPrefix);
        }
    }

    public IReadOnlyCollection<string> ForceRemappedNames => _forceRemappedNames;

    [AllowNull]
    public IReadOnlyDictionary<string, string> RemappedTypeNames
    {
        get
        {
            return _remappedTypeNames;
        }

        init
        {
            AddRange(_remappedTypeNames, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> RemappedFieldNames
    {
        get
        {
            return _remappedFieldNames;
        }

        init
        {
            AddRange(_remappedFieldNames, value);
        }
    }

    [AllowNull]
    public string TestOutputLocation
    {
        get
        {
            return _testOutputLocation;
        }

        init
        {
            _testOutputLocation = string.IsNullOrWhiteSpace(value) ? DefaultTestOutputLocationValue : Path.GetFullPath(value);
        }
    }

    // The preprocessor symbol that, in single-file C# output, wraps the whole generated file in a
    // leading `#if <symbol>` and trailing `#endif`. Empty (the default) emits no conditional. This
    // lets a consumer that can't conditionally exclude files at the project level (e.g. Unity, which
    // owns the .csproj) generate several variants of a file and select one via a build symbol.
    [AllowNull]
    public string WithConditional
    {
        get
        {
            return _withConditional;
        }

        init
        {
            _withConditional = string.IsNullOrWhiteSpace(value) ? DefaultWithConditionalValue : value.Trim();
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> TraversalNames
    {
        get
        {
            return _traversalNames;
        }

        init
        {
            AddRange(_traversalNames, value, StringExtensions.NormalizePath);
            AddRange(_traversalNames, value, StringExtensions.NormalizeFullPath);
        }
    }

    public IReadOnlyDictionary<string, PInvokeGeneratorUnsafeModifier> WithModifiers
    {
        get
        {
            return _withModifiers;
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            if (value.Count != 0 && !GenerateUnsafeEvolution)
            {
                throw new ArgumentException("Modifiers require unsafe evolution generation.", nameof(value));
            }

            foreach (var (name, modifier) in value)
            {
                if (string.IsNullOrWhiteSpace(name) || (modifier != PInvokeGeneratorUnsafeModifier.Safe && modifier != PInvokeGeneratorUnsafeModifier.Unsafe))
                {
                    throw new ArgumentException("Expected a declaration name and a supported modifier.", nameof(value));
                }
                _withModifiers.Add(name, modifier);
            }
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, AccessSpecifier> WithAccessSpecifiers
    {
        get
        {
            return _withAccessSpecifiers;
        }

        init
        {
            AddRange(_withAccessSpecifiers, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, IReadOnlyList<string>> WithAttributes
    {
        get
        {
            return _withAttributes;
        }

        init
        {
            AddRange(_withAttributes, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, IReadOnlyList<string>> WithBases
    {
        get
        {
            return _withBases;
        }

        init
        {
            AddRange(_withBases, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithCallConvs
    {
        get
        {
            return _withCallConvs;
        }

        init
        {
            AddRange(_withCallConvs, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithClasses
    {
        get
        {
            return _withClasses;
        }

        init
        {
            AddRange(_withClasses, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithEnumMemberStrip
    {
        get
        {
            return _withEnumMemberStrip;
        }

        init
        {
            AddRange(_withEnumMemberStrip, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, Guid> WithGuids
    {
        get
        {
            return _withGuids;
        }

        init
        {
            AddRange(_withGuids, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithLengths
    {
        get
        {
            return _withLengths;
        }

        init
        {
            AddRange(_withLengths, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithLibraryPaths
    {
        get
        {
            return _withLibraryPaths;
        }

        init
        {
            AddRange(_withLibraryPaths, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithManualImports
    {
        get
        {
            return _withManualImports;
        }

        init
        {
            AddRange(_withManualImports, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithNamespaces
    {
        get
        {
            return _withNamespaces;
        }

        init
        {
            AddRange(_withNamespaces, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithConstantFoldedValues
    {
        get
        {
            return _withConstantFoldedValues;
        }

        init
        {
            AddRange(_withConstantFoldedValues, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithEqualityMembers
    {
        get
        {
            return _withEqualityMembers;
        }

        init
        {
            AddRange(_withEqualityMembers, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithReadonlys
    {
        get
        {
            return _withReadonlys;
        }

        init
        {
            AddRange(_withReadonlys, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithSetLastErrors
    {
        get
        {
            return _withSetLastErrors;
        }

        init
        {
            AddRange(_withSetLastErrors, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithSuppressGCTransitions
    {
        get
        {
            return _withSuppressGCTransitions;
        }

        init
        {
            AddRange(_withSuppressGCTransitions, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, (string Name, PInvokeGeneratorTransparentStructKind Kind)> WithTransparentStructs
    {
        get
        {
            return _withTransparentStructs;
        }

        init
        {
            AddRange(_withTransparentStructs, value, RemoveAtPrefix);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithTypes
    {
        get
        {
            return _withTypes;
        }

        init
        {
            AddRange(_withTypes, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, IReadOnlyList<string>> WithUsings
    {
        get
        {
            return _withUsings;
        }

        init
        {
            AddRange(_withUsings, value);
        }
    }

    [AllowNull]
    public IReadOnlyDictionary<string, string> WithPackings
    {
        get
        {
            return _withPackings;
        }

        init
        {
            AddRange(_withPackings, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutAccessSpecifiers
    {
        get
        {
            return _withoutAccessSpecifiers;
        }

        init
        {
            AddRange(_withoutAccessSpecifiers, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutAttributes
    {
        get
        {
            return _withoutAttributes;
        }

        init
        {
            AddRange(_withoutAttributes, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutCallConvs
    {
        get
        {
            return _withoutCallConvs;
        }

        init
        {
            AddRange(_withoutCallConvs, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutConstantFoldedValues
    {
        get
        {
            return _withoutConstantFoldedValues;
        }

        init
        {
            AddRange(_withoutConstantFoldedValues, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutEnumMemberStrip
    {
        get
        {
            return _withoutEnumMemberStrip;
        }

        init
        {
            AddRange(_withoutEnumMemberStrip, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutEqualityMembers
    {
        get
        {
            return _withoutEqualityMembers;
        }

        init
        {
            AddRange(_withoutEqualityMembers, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutLibraryPaths
    {
        get
        {
            return _withoutLibraryPaths;
        }

        init
        {
            AddRange(_withoutLibraryPaths, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutReadonlys
    {
        get
        {
            return _withoutReadonlys;
        }

        init
        {
            AddRange(_withoutReadonlys, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutSetLastErrors
    {
        get
        {
            return _withoutSetLastErrors;
        }

        init
        {
            AddRange(_withoutSetLastErrors, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutSuppressGCTransitions
    {
        get
        {
            return _withoutSuppressGCTransitions;
        }

        init
        {
            AddRange(_withoutSuppressGCTransitions, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutTypes
    {
        get
        {
            return _withoutTypes;
        }

        init
        {
            AddRange(_withoutTypes, value);
        }
    }

    [AllowNull]
    public IReadOnlyCollection<string> WithoutUsings
    {
        get
        {
            return _withoutUsings;
        }

        init
        {
            AddRange(_withoutUsings, value);
        }
    }

    public static AccessSpecifier ConvertStringToAccessSpecifier(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        return input.Equals("internal", StringComparison.OrdinalIgnoreCase) ? AccessSpecifier.Internal
             : input.Equals("private", StringComparison.OrdinalIgnoreCase) ? AccessSpecifier.Private
             : input.Equals("private protected", StringComparison.OrdinalIgnoreCase) ? AccessSpecifier.PrivateProtected
             : input.Equals("protected", StringComparison.OrdinalIgnoreCase) ? AccessSpecifier.Protected
             : input.Equals("protected internal", StringComparison.OrdinalIgnoreCase) ? AccessSpecifier.ProtectedInternal
             : input.Equals("public", StringComparison.OrdinalIgnoreCase) ? AccessSpecifier.Public : AccessSpecifier.None;
    }

    private static void AddRange<TValue>(Dictionary<string, TValue> dictionary, IEnumerable<KeyValuePair<string, TValue>>? keyValuePairs)
    {
        if (keyValuePairs != null)
        {
            foreach (var keyValuePair in keyValuePairs)
            {
                // Use the indexer, rather than Add, so that any
                // default mappings can be overwritten if desired.
                dictionary[keyValuePair.Key] = keyValuePair.Value;
            }
        }
    }

    private static void AddRange<TInput, TValue>(Dictionary<string, TValue> dictionary, IEnumerable<KeyValuePair<string, TInput>>? keyValuePairs, Func<TInput, TValue> convert)
    {
        if (keyValuePairs != null)
        {
            foreach (var keyValuePair in keyValuePairs)
            {
                // Use the indexer, rather than Add, so that any
                // default mappings can be overwritten if desired.
                dictionary[keyValuePair.Key] = convert(keyValuePair.Value);
            }
        }
    }

    private static void AddRange<TInput>(HashSet<TInput> hashSet, IEnumerable<TInput>? keys)
    {
        if (keys != null)
        {
            foreach (var key in keys)
            {
                _ = hashSet.Add(key);
            }
        }
    }

    private static void AddRange<TInput, TValue>(HashSet<TValue> hashSet, IEnumerable<TInput>? keys, Func<TInput, TValue> convert)
    {
        if (keys != null)
        {
            foreach (var key in keys)
            {
                _ = hashSet.Add(convert(key));
            }
        }
    }

    private static void AddRange<TInput>(HashSet<string> hashSet, IEnumerable<KeyValuePair<string, TInput>>? keyValuePairs, Func<TInput, bool> shouldAdd)
    {
        if (keyValuePairs != null)
        {
            foreach (var keyValuePair in keyValuePairs)
            {
                if (shouldAdd(keyValuePair.Value))
                {
                    _ = hashSet.Add(keyValuePair.Key);
                }
            }
        }
    }

    private static string RemoveAtPrefix(string value) => ValueStartsWithAt(value) ? value[1..] : value;

    private static (string, PInvokeGeneratorTransparentStructKind) RemoveAtPrefix((string Name, PInvokeGeneratorTransparentStructKind Kind) value) => (ValueStartsWithAt(value.Name) ? value.Name[1..] : value.Name, value.Kind);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Globalization", "CA1307:SpecifyStringComparison", Justification = "The single-character overload uses ordinal comparison.")]
    private static bool ValueStartsWithAt(string value) => value.StartsWith('@');
}
