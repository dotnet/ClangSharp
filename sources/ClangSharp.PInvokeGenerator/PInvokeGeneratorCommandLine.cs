// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using ClangSharp.Interop;
using static ClangSharp.Interop.CXTranslationUnit_Flags;
using static ClangSharp.PInvokeGeneratorConfigurationOptions;

namespace ClangSharp;

/// <summary>Represents the arguments parsed for a P/Invoke generator invocation.</summary>
public sealed partial class PInvokeGeneratorCommandLine
{
    private const string Name = "ClangSharpPInvokeGenerator";
    private const string Description = "ClangSharp P/Invoke Binding Generator";

    private const string WildcardsTitle = "Wildcards:";
    private const string Wildcards = "Many name-matching options accept glob patterns using `*` (matches any run of characters, including qualification separators) and `?` (matches a single character); `::` and `.` are treated as equivalent separators and matching is case-sensitive. An exact match always wins over a glob, and among globs the most specific (the most literal characters) wins. Many `--with-*` options also accept a bare `*` as a catch-all that applies a rule to everything; for value options it is written `*=value` (e.g. --with-access-specifier *=Internal makes all generated code internal). Each such option has a paired `--without-<name>` option that opts a specific declaration (by exact name or glob) back out of its `*` catch-all (e.g. --with-access-specifier *=Internal --without-access-specifier Foo). To opt everything in and exclude piecemeal, use the include (-i) and exclude (-e) options together; they are already an opt-in/opt-out pair and likewise accept globs.";

    private const string MoreInfoTitle = "More information:";
    private const string MoreInfo = "See https://github.com/dotnet/ClangSharp/blob/main/docs/generating-bindings-best-practices.md for a guide on structuring a generation project and using these options.";

    // Canonical boolean `-c` switches. `Inverted` means the underlying flag records the *opposite*
    // of the switch's sense, so `generate-x=false` sets the flag (the legacy `exclude-*`/`dont-*`
    // behavior) and `generate-x=true` (or bare `generate-x`) clears it.
    private static readonly Dictionary<string, (PInvokeGeneratorConfigurationOptions Flag, bool Inverted)> s_booleanConfigSwitches = new(StringComparer.Ordinal)
    {
        ["generate-aggressive-inlining"] = (GenerateAggressiveInlining, false),
        ["generate-callconv-member-function"] = (GenerateCallConvMemberFunction, false),
        ["generate-cpp-attributes"] = (GenerateCppAttributes, false),
        ["generate-disable-runtime-marshalling"] = (GenerateDisableRuntimeMarshalling, false),
        ["generate-doc-includes"] = (GenerateDocIncludes, false),
        ["generate-extern-variables"] = (GenerateExternVariables, false),
        ["generate-file-scoped-namespaces"] = (GenerateFileScopedNamespaces, false),
        ["generate-fixed-buffer-indexer-overloads"] = (GenerateFixedBufferIndexerOverloads, false),
        ["generate-guid-member"] = (GenerateGuidMember, false),
        ["generate-helper-types"] = (GenerateHelperTypes, false),
        ["generate-macro-bindings"] = (GenerateMacroBindings, false),
        ["generate-marker-interfaces"] = (GenerateMarkerInterfaces, false),
        ["generate-native-alignment-attribute"] = (GenerateNativeAlignmentAttribute, false),
        ["generate-native-bitfield-attribute"] = (GenerateNativeBitfieldAttribute, false),
        ["generate-native-inheritance-attribute"] = (GenerateNativeInheritanceAttribute, false),
        ["generate-generic-pointer-wrapper"] = (GenerateGenericPointerWrapper, false),
        ["generate-objective-c-bindings"] = (GenerateObjectiveCBindings, false),
        ["generate-setslastsystemerror-attribute"] = (GenerateSetsLastSystemErrorAttribute, false),
        ["generate-template-bindings"] = (GenerateTemplateBindings, false),
        ["generate-unmanaged-constants"] = (GenerateUnmanagedConstants, false),
        ["generate-vtbl-index-attribute"] = (GenerateVtblIndexAttribute, false),

        // Inverted: the flag records an exclusion/opt-out, so `=false` opts the feature out.
        ["generate-anonymous-field-helpers"] = (ExcludeAnonymousFieldHelpers, true),
        ["generate-com-proxies"] = (ExcludeComProxies, true),
        ["generate-default-remappings"] = (NoDefaultRemappings, true),
        ["generate-empty-records"] = (ExcludeEmptyRecords, true),
        ["generate-enum-operators"] = (ExcludeEnumOperators, true),
        ["generate-enum-member-type-name"] = (StripEnumMemberTypeName, true),
        ["generate-fnptr-codegen"] = (ExcludeFnptrCodegen, true),
        ["generate-funcs-with-body"] = (ExcludeFunctionsWithBody, true),
        ["generate-nint-codegen"] = (ExcludeNIntCodegen, true),
        ["generate-using-statics-for-enums"] = (DontUseUsingStaticsForEnums, true),
        ["generate-using-statics-for-guid-members"] = (DontUseUsingStaticsForGuidMember, true),

        // Diagnostics; positive booleans that keep their `log-` prefix.
        ["log-exclusions"] = (LogExclusions, false),
        ["log-potential-typedef-remappings"] = (LogPotentialTypedefRemappings, false),
        ["log-visited-files"] = (LogVisitedFiles, false),
    };

    // Legacy `-c` spellings mapped to their canonical replacement. Still accepted, but emit a
    // deprecation warning and are hidden from the `-c help` listing.
    private static readonly Dictionary<string, string> s_deprecatedConfigSwitches = new(StringComparer.Ordinal)
    {
        ["compatible-codegen"] = "codegen=compatible",
        ["default-codegen"] = "codegen=default",
        ["latest-codegen"] = "codegen=latest",
        ["preview-codegen"] = "codegen=preview",
        ["single-file"] = "file=single",
        ["multi-file"] = "file=multi",
        ["windows-types"] = "types=windows",
        ["unix-types"] = "types=unix",
        ["explicit-vtbls"] = "vtbls=explicit",
        ["implicit-vtbls"] = "vtbls=implicit",
        ["trimmable-vtbls"] = "vtbls=trimmable",
        ["exclude-anonymous-field-helpers"] = "generate-anonymous-field-helpers=false",
        ["exclude-com-proxies"] = "generate-com-proxies=false",
        ["exclude-default-remappings"] = "generate-default-remappings=false",
        ["no-default-remappings"] = "generate-default-remappings=false",
        ["default-remappings"] = "generate-default-remappings=true",
        ["exclude-empty-records"] = "generate-empty-records=false",
        ["exclude-enum-operators"] = "generate-enum-operators=false",
        ["exclude-fnptr-codegen"] = "generate-fnptr-codegen=false",
        ["exclude-funcs-with-body"] = "generate-funcs-with-body=false",
        ["exclude-nint-codegen"] = "generate-nint-codegen=false",
        ["exclude-using-statics-for-enums"] = "generate-using-statics-for-enums=false",
        ["dont-use-using-statics-for-enums"] = "generate-using-statics-for-enums=false",
        ["exclude-using-statics-for-guid-members"] = "generate-using-statics-for-guid-members=false",
        ["dont-use-using-statics-for-guid-members"] = "generate-using-statics-for-guid-members=false",
        ["strip-enum-member-type-name"] = "generate-enum-member-type-name=false",
    };

    private readonly List<Diagnostic> _parseDiagnostics = [];

    /// <summary>Gets the configuration, or <see langword="null"/> if parsing failed or help or version information was requested.</summary>
    public PInvokeGeneratorConfiguration? Configuration { get; }

    /// <summary>Gets the input file names as supplied on the command line.</summary>
    public IReadOnlyList<string> Files { get; } = [];

    /// <summary>Gets the base directory for relative input file names.</summary>
    public string FileDirectory { get; } = "";

    /// <summary>Gets the arguments to pass to Clang when parsing each input file.</summary>
    public IReadOnlyList<string> ClangCommandLineArgs { get; } = [];

    /// <summary>Gets the flags to use when creating translation units.</summary>
    public CXTranslationUnit_Flags TranslationFlags { get; }

    /// <summary>Gets the diagnostics from argument parsing and configuration, excluding binding generation diagnostics.</summary>
    public IReadOnlyList<Diagnostic> ParseDiagnostics => _parseDiagnostics;

    /// <summary>Gets a value indicating whether parsing produced a usable configuration.</summary>
    [MemberNotNullWhen(true, nameof(Configuration))]
    public bool IsSuccessful => Configuration is not null;

    /// <summary>Gets a value indicating whether general help was requested.</summary>
    public bool IsHelpRequested => _helpOption.IsPresent;

    /// <summary>Gets a value indicating whether configuration switch help was requested.</summary>
    public bool IsConfigHelpRequested { get; }

    /// <summary>Gets a value indicating whether version information was requested.</summary>
    public bool IsVersionRequested => _versionOption.IsPresent;

    /// <summary>Parses generator arguments, expanding response files referenced with <c>@</c>.</summary>
    /// <param name="args">The arguments without the executable name.</param>
    /// <returns>The parsed options and any diagnostics. Check <see cref="IsSuccessful"/> before generating bindings.</returns>
    public static PInvokeGeneratorCommandLine Parse(params string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return new PInvokeGeneratorCommandLine(args);
    }

    /// <summary>Writes the generator usage and option descriptions.</summary>
    /// <param name="writer">The destination for the help text.</param>
    public static void WriteHelp(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        new PInvokeGeneratorCommandLine().CreateParser().WriteHelp(writer, Name, Description, WildcardsTitle, Wildcards, MoreInfoTitle, MoreInfo);
    }

    /// <summary>Writes the available configuration switches.</summary>
    /// <param name="writer">The destination for the help text.</param>
    public static void WriteConfigHelp(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        CommandLineParser.WriteOptionHelp(writer, new PInvokeGeneratorCommandLine()._configOption, s_configOptions);
    }

    private PInvokeGeneratorCommandLine()
    {
    }

    private PInvokeGeneratorCommandLine(string[] args)
    {
        var parser = CreateParser();
        parser.Parse(args);

        if (IsHelpRequested || IsVersionRequested)
        {
            return;
        }

        var diagnostics = _parseDiagnostics;
        diagnostics.AddRange(parser.Diagnostics);

        var additionalArgs = _additionalOption.GetValues();
        var configSwitches = _configOption.GetValues();
        var generateSwitches = _generateOption.GetValues();
        var logSwitches = _logOption.GetValues();
        var defineMacros = _defineMacros.GetValues();
        var excludedNames = _excludedNames.GetValues();
        Files = _files.GetValues();
        FileDirectory = _fileDirectory.SingleValue;
        var headerFile = _headerFile.SingleValue;
        var includedNames = _includedNames.GetValues();
        var includeDirectories = _includeDirectories.GetValues();
        var language = _language.SingleValue;
        var libraryPath = _libraryPath.SingleValue;
        var methodClassName = _methodClassName.SingleValue;
        var methodPrefixToStrip = _methodPrefixToStrip.SingleValue;
        var typePrefixToStrip = _typePrefixToStrip.SingleValue;
        var nativeTypeNamesToStrip = _nativeTypeNamesToStrip.GetValues();
        var namespaceName = _namespaceName.SingleValue;
        var outputLocation = _outputLocation.SingleValue;
        var remappedNameValuePairs = _remappedNameValuePairs.GetValues();
        var remappedTypeNameValuePairs = _remappedTypeNameValuePairs.GetValues();
        var remappedFieldNameValuePairs = _remappedFieldNameValuePairs.GetValues();
        var std = _std.SingleValue;
        var testOutputLocation = _testOutputLocation.SingleValue;
        var traversalNames = _traversalNames.GetValues();
        var withConditional = _withConditional.SingleValue;
        var withAccessSpecifierNameValuePairs = _withAccessSpecifierNameValuePairs.GetValues();
        var withAttributeNameValuePairs = _withAttributeNameValuePairs.GetValues();
        var withBaseNameValuePairs = _withBaseNameValuePairs.GetValues();
        var withCallConvNameValuePairs = _withCallConvNameValuePairs.GetValues();
        var withClassNameValuePairs = _withClassNameValuePairs.GetValues();
        var withConstantFoldedValues = _withConstantFoldedValues.GetValues();
        var withEnumMemberStripNameValuePairs = _withEnumMemberStripNameValuePairs.GetValues();
        var withEqualityMembers = _withEqualityMembers.GetValues();
        var withGuidNameValuePairs = _withGuidNameValuePairs.GetValues();
        var withLengthNameValuePairs = _withLengthNameValuePairs.GetValues();
        var withLibraryPathNameValuePairs = _withLibraryPathNameValuePairs.GetValues();
        var withManualImports = _withManualImports.GetValues();
        var withNamespaceNameValuePairs = _withNamespaceNameValuePairs.GetValues();
        var withReadonlys = _withReadonlys.GetValues();
        var withSetLastErrors = _withSetLastErrors.GetValues();
        var withSuppressGCTransitions = _withSuppressGCTransitions.GetValues();
        var withTransparentStructNameValuePairs = _withTransparentStructNameValuePairs.GetValues();
        var withTypeNameValuePairs = _withTypeNameValuePairs.GetValues();
        var withUsingNameValuePairs = _withUsingNameValuePairs.GetValues();
        var withPackingNameValuePairs = _withPackingNameValuePairs.GetValues();
        var withoutAccessSpecifiers = _withoutAccessSpecifiers.GetValues();
        var withoutAttributes = _withoutAttributes.GetValues();
        var withoutCallConvs = _withoutCallConvs.GetValues();
        var withoutConstantFoldedValues = _withoutConstantFoldedValues.GetValues();
        var withoutEnumMemberStrip = _withoutEnumMemberStrip.GetValues();
        var withoutEqualityMembers = _withoutEqualityMembers.GetValues();
        var withoutLibraryPaths = _withoutLibraryPaths.GetValues();
        var withoutReadonlys = _withoutReadonlys.GetValues();
        var withoutSetLastErrors = _withoutSetLastErrors.GetValues();
        var withoutSuppressGCTransitions = _withoutSuppressGCTransitions.GetValues();
        var withoutTypes = _withoutTypes.GetValues();
        var withoutUsings = _withoutUsings.GetValues();

        if (!Enum.TryParse<PInvokeGeneratorOutputMode>(_outputMode.SingleValue, ignoreCase: true, out var outputMode))
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized output mode: {_outputMode.SingleValue}. Must be one of CSharp or Xml"));
        }

        if (Files.Count == 0)
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "No input C/C++ files provided. Use --file or -f"));
        }

        if (string.IsNullOrWhiteSpace(namespaceName))
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "No namespace provided. Use --namespace or -n"));
        }

        if (string.IsNullOrWhiteSpace(outputLocation))
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "No output file location provided. Use --output or -o"));
        }

        ParseKeyValuePairs(remappedNameValuePairs, diagnostics, out Dictionary<string, string> remappedNames);
        ParseKeyValuePairs(remappedTypeNameValuePairs, diagnostics, out Dictionary<string, string> remappedTypeNames);
        ParseKeyValuePairs(remappedFieldNameValuePairs, diagnostics, out Dictionary<string, string> remappedFieldNames);
        ParseKeyValuePairs(withAccessSpecifierNameValuePairs, diagnostics, out Dictionary<string, AccessSpecifier> withAccessSpecifiers);
        ParseKeyValuePairs(withAttributeNameValuePairs, diagnostics, out Dictionary<string, IReadOnlyList<string>> withAttributes);
        ParseKeyValuePairs(withBaseNameValuePairs, diagnostics, out Dictionary<string, IReadOnlyList<string>> withBases);
        ParseKeyValuePairs(withCallConvNameValuePairs, diagnostics, out Dictionary<string, string> withCallConvs);
        ParseKeyValuePairs(withClassNameValuePairs, diagnostics, out Dictionary<string, string> withClasses);
        ParseKeyValuePairs(withEnumMemberStripNameValuePairs, diagnostics, out Dictionary<string, string> withEnumMemberStrip);
        ParseKeyValuePairs(withGuidNameValuePairs, diagnostics, out Dictionary<string, Guid> withGuids);
        ParseKeyValuePairs(withLengthNameValuePairs, diagnostics, out Dictionary<string, string> withLengths);
        ParseKeyValuePairs(withLibraryPathNameValuePairs, diagnostics, out Dictionary<string, string> withLibraryPaths);
        ParseKeyValuePairs(withNamespaceNameValuePairs, diagnostics, out Dictionary<string, string> withNamespaces);
        ParseKeyValuePairs(withTransparentStructNameValuePairs, diagnostics, out Dictionary<string, (string, PInvokeGeneratorTransparentStructKind)> withTransparentStructs);
        ParseKeyValuePairs(withTypeNameValuePairs, diagnostics, out Dictionary<string, string> withTypes);
        ParseKeyValuePairs(withUsingNameValuePairs, diagnostics, out Dictionary<string, IReadOnlyList<string>> withUsings);
        ParseKeyValuePairs(withPackingNameValuePairs, diagnostics, out Dictionary<string, string> withPackings);

        foreach (var key in withTransparentStructs.Keys)
        {
            if (!remappedNames.TryAdd(key, key))
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"'{key}' was specified in both --remap and --with-transparent-struct."));
            }
        }

        var configOptions = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? PInvokeGeneratorConfigurationOptions.None : PInvokeGeneratorConfigurationOptions.GenerateUnixTypes;

        // `--generate` and `--log` are the canonical homes for the feature and diagnostic switches;
        // the name is the `-c generate-*`/`log-*` token with its prefix stripped.
        foreach (var generateSwitchRaw in generateSwitches)
        {
            var (name, value, hasValue) = SplitConfigSwitch(generateSwitchRaw);
            configOptions = ApplyFullConfigSwitch($"generate-{name}", value, configOptions, testOutputLocation, diagnostics);
        }

        foreach (var logSwitchRaw in logSwitches)
        {
            var (name, value, hasValue) = SplitConfigSwitch(logSwitchRaw);
            configOptions = ApplyFullConfigSwitch($"log-{name}", value, configOptions, testOutputLocation, diagnostics);
        }

        // `-c` now only carries the four mode families (codegen/file/types/vtbls) plus `help`. The
        // old feature/diagnostic and legacy spellings are still accepted, but route to the dedicated
        // `--generate`/`--log` options with a deprecation warning.
        foreach (var configSwitchRaw in configSwitches)
        {
            var (configSwitch, configSwitchValue, hasValue) = SplitConfigSwitch(configSwitchRaw);

            switch (configSwitch)
            {
                case "?":
                case "h":
                case "help":
                {
                    IsConfigHelpRequested = true;
                    break;
                }

                case "codegen":
                case "file":
                case "types":
                case "vtbls":
                {
                    configOptions = ApplyFullConfigSwitch(configSwitch, configSwitchValue, configOptions, testOutputLocation, diagnostics);
                    break;
                }

                default:
                {
                    // Resolve any legacy spelling so we can classify the canonical target and point
                    // the user at the new option in a single warning.
                    var canonicalSwitch = configSwitch;
                    var canonicalValue = configSwitchValue;

                    if (s_deprecatedConfigSwitches.TryGetValue(configSwitch, out var canonical))
                    {
                        var canonicalSeparator = canonical.IndexOf('=', StringComparison.Ordinal);
                        canonicalSwitch = canonicalSeparator >= 0 ? canonical[..canonicalSeparator] : canonical;
                        canonicalValue = canonicalSeparator >= 0 ? canonical[(canonicalSeparator + 1)..] : "";
                        hasValue = canonicalSeparator >= 0;
                    }

                    if (canonicalSwitch.StartsWith("generate-", StringComparison.Ordinal))
                    {
                        var name = canonicalSwitch["generate-".Length..];
                        var suggestion = hasValue ? $"--generate {name}={canonicalValue}" : $"--generate {name}";
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Warning, $"Config option '-c {configSwitch}' is deprecated and will be removed in a future release. Use '{suggestion}' instead."));
                        configOptions = ApplyFullConfigSwitch(canonicalSwitch, canonicalValue, configOptions, testOutputLocation, diagnostics);
                    }
                    else if (canonicalSwitch.StartsWith("log-", StringComparison.Ordinal))
                    {
                        var name = canonicalSwitch["log-".Length..];
                        var suggestion = hasValue ? $"--log {name}={canonicalValue}" : $"--log {name}";
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Warning, $"Config option '-c {configSwitch}' is deprecated and will be removed in a future release. Use '{suggestion}' instead."));
                        configOptions = ApplyFullConfigSwitch(canonicalSwitch, canonicalValue, configOptions, testOutputLocation, diagnostics);
                    }
                    else
                    {
                        // A canonical/legacy mode family (or an unrecognized switch); ApplyConfigSwitch
                        // reports the legacy-spelling warning or the unrecognized-switch error.
                        configOptions = ApplyFullConfigSwitch(configSwitch, configSwitchValue, configOptions, testOutputLocation, diagnostics);
                    }
                    break;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(testOutputLocation) && (configOptions & PInvokeGeneratorConfigurationOptions.GenerateTestsNUnit) == 0 && (configOptions & PInvokeGeneratorConfigurationOptions.GenerateTestsXUnit) == 0)
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "No test format provided. Use --config generate-tests-nunit or --config generate-tests-xunit"));
        }

        if (IsConfigHelpRequested)
        {
            diagnostics.Clear();
            return;
        }

        if (diagnostics.Exists(static diagnostic => diagnostic.Level == DiagnosticLevel.Error))
        {
            return;
        }

        try
        {
            Configuration = new PInvokeGeneratorConfiguration(language, std, namespaceName, outputLocation, headerFile, outputMode, configOptions) {
                DefaultClass = methodClassName,
                ExcludedNames = excludedNames,
                IncludedNames = includedNames,
                LibraryPath = libraryPath,
                MethodPrefixToStrip = methodPrefixToStrip,
                TypePrefixToStrip = typePrefixToStrip,
                NativeTypeNamesToStrip = nativeTypeNamesToStrip,
                RemappedNames = remappedNames,
                RemappedTypeNames = remappedTypeNames,
                RemappedFieldNames = remappedFieldNames,
                TraversalNames = traversalNames,
                TestOutputLocation = testOutputLocation,
                WithAccessSpecifiers = withAccessSpecifiers,
                WithAttributes = withAttributes,
                WithBases = withBases,
                WithCallConvs = withCallConvs,
                WithClasses = withClasses,
                WithConditional = withConditional,
                WithConstantFoldedValues = withConstantFoldedValues,
                WithEnumMemberStrip = withEnumMemberStrip,
                WithEqualityMembers = withEqualityMembers,
                WithGuids = withGuids,
                WithLengths = withLengths,
                WithLibraryPaths = withLibraryPaths,
                WithManualImports = withManualImports,
                WithNamespaces = withNamespaces,
                WithReadonlys = withReadonlys,
                WithSetLastErrors = withSetLastErrors,
                WithSuppressGCTransitions = withSuppressGCTransitions,
                WithTransparentStructs = withTransparentStructs,
                WithTypes = withTypes,
                WithUsings = withUsings,
                WithPackings = withPackings,
                WithoutAccessSpecifiers = withoutAccessSpecifiers,
                WithoutAttributes = withoutAttributes,
                WithoutCallConvs = withoutCallConvs,
                WithoutConstantFoldedValues = withoutConstantFoldedValues,
                WithoutEnumMemberStrip = withoutEnumMemberStrip,
                WithoutEqualityMembers = withoutEqualityMembers,
                WithoutLibraryPaths = withoutLibraryPaths,
                WithoutReadonlys = withoutReadonlys,
                WithoutSetLastErrors = withoutSetLastErrors,
                WithoutSuppressGCTransitions = withoutSuppressGCTransitions,
                WithoutTypes = withoutTypes,
                WithoutUsings = withoutUsings,
            };
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, e.Message));
            return;
        }

        var clangArgs = new List<string> { $"--language={Configuration.Language}" };

        if (!string.IsNullOrWhiteSpace(Configuration.LanguageStandard))
        {
            clangArgs.Add($"--std={Configuration.LanguageStandard}");
        }

        clangArgs.Add("-Wno-pragma-once-outside-header");
        clangArgs.AddRange(includeDirectories.Select(static path => $"--include-directory={path}"));
        clangArgs.AddRange(defineMacros.Select(static macro => $"--define-macro={macro}"));
        clangArgs.AddRange(additionalArgs);
        ClangCommandLineArgs = AddResourceDirectory([.. clangArgs], additionalArgs);

        TranslationFlags = CXTranslationUnit_IncludeAttributedTypes | CXTranslationUnit_VisitImplicitAttributes;

        if (Configuration.GenerateMacroBindings)
        {
            TranslationFlags |= CXTranslationUnit_DetailedPreprocessingRecord;
        }
    }

    // Splits a `name` or `name=value` switch token. HasValue distinguishes a bare switch from one
    // that carried an explicit value, which callers use when suggesting the replacement spelling.
    private static (string Name, string Value, bool HasValue) SplitConfigSwitch(string raw)
    {
        var separatorIndex = raw.IndexOf('=', StringComparison.Ordinal);
        return separatorIndex >= 0
            ? (raw[..separatorIndex], raw[(separatorIndex + 1)..], true)
            : (raw, "", false);
    }

    // Applies a `-c`/`--generate`/`--log` switch, handling the two test-generation switches that
    // need the test output location and delegating everything else to ApplyConfigSwitch.
    internal static PInvokeGeneratorConfigurationOptions ApplyFullConfigSwitch(string configSwitch, string configSwitchValue, PInvokeGeneratorConfigurationOptions configOptions, string? testOutputLocation, List<Diagnostic> diagnostics)
    {
        switch (configSwitch)
        {
            case "generate-tests-nunit":
            {
                if (!TryParseConfigBool(configSwitch, configSwitchValue, diagnostics, out var enable))
                {
                    return configOptions;
                }

                if (!enable)
                {
                    return configOptions & ~GenerateTestsNUnit;
                }

                if (string.IsNullOrWhiteSpace(testOutputLocation))
                {
                    diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "No test output file location provided. Use --test-output or -to"));
                }

                if ((configOptions & GenerateTestsXUnit) != 0)
                {
                    diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "Cannot generate both NUnit and XUnit tests."));
                }

                return configOptions | GenerateTestsNUnit;
            }

            case "generate-tests-xunit":
            {
                if (!TryParseConfigBool(configSwitch, configSwitchValue, diagnostics, out var enable))
                {
                    return configOptions;
                }

                if (!enable)
                {
                    return configOptions & ~GenerateTestsXUnit;
                }

                if (string.IsNullOrWhiteSpace(testOutputLocation))
                {
                    diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "No test output file location provided. Use --test-output or -to"));
                }

                if ((configOptions & GenerateTestsNUnit) != 0)
                {
                    diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "Cannot generate both NUnit and XUnit tests."));
                }

                return configOptions | GenerateTestsXUnit;
            }

            default:
            {
                return ApplyConfigSwitch(configSwitch, configSwitchValue, configOptions, diagnostics);
            }
        }
    }

    // Applies a single non-test, non-help `-c` switch, resolving deprecated spellings to their
    // canonical form first. Returns the updated options; recognized-but-invalid input is reported
    // via diagnostics and leaves the options otherwise unchanged.
    internal static PInvokeGeneratorConfigurationOptions ApplyConfigSwitch(string configSwitch, string configSwitchValue, PInvokeGeneratorConfigurationOptions configOptions, List<Diagnostic> diagnostics)
    {
        if (s_deprecatedConfigSwitches.TryGetValue(configSwitch, out var canonical))
        {
            diagnostics.Add(new Diagnostic(DiagnosticLevel.Warning, $"Config option '{configSwitch}' is deprecated and will be removed in a future release. Use '{canonical}' instead."));

            var canonicalSeparator = canonical.IndexOf('=', StringComparison.Ordinal);
            configSwitch = canonicalSeparator >= 0 ? canonical[..canonicalSeparator] : canonical;
            configSwitchValue = canonicalSeparator >= 0 ? canonical[(canonicalSeparator + 1)..] : "";
        }

        switch (configSwitch)
        {
            case "codegen":
            {
                switch (configSwitchValue)
                {
                    case "compatible":
                    {
                        configOptions |= GenerateCompatibleCode;
                        configOptions &= ~(GenerateLatestCode | GeneratePreviewCode);
                        break;
                    }

                    case "" or "default":
                    {
                        configOptions &= ~(GenerateCompatibleCode | GenerateLatestCode | GeneratePreviewCode);
                        break;
                    }

                    case "latest":
                    {
                        configOptions |= GenerateLatestCode;
                        configOptions &= ~(GenerateCompatibleCode | GeneratePreviewCode);
                        break;
                    }

                    case "preview":
                    {
                        configOptions |= GeneratePreviewCode;
                        configOptions &= ~(GenerateCompatibleCode | GenerateLatestCode);
                        break;
                    }

                    default:
                    {
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized codegen value: {configSwitchValue}. Expected 'compatible', 'default', 'latest', or 'preview'."));
                        break;
                    }
                }
                return configOptions;
            }

            case "file":
            {
                switch (configSwitchValue)
                {
                    case "" or "single":
                    {
                        configOptions &= ~GenerateMultipleFiles;
                        break;
                    }

                    case "multi":
                    {
                        configOptions |= GenerateMultipleFiles;
                        break;
                    }

                    default:
                    {
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized file value: {configSwitchValue}. Expected 'single' or 'multi'."));
                        break;
                    }
                }
                return configOptions;
            }

            case "types":
            {
                switch (configSwitchValue)
                {
                    case "" or "windows":
                    {
                        configOptions &= ~GenerateUnixTypes;
                        break;
                    }

                    case "unix":
                    {
                        configOptions |= GenerateUnixTypes;
                        break;
                    }

                    default:
                    {
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized types value: {configSwitchValue}. Expected 'windows' or 'unix'."));
                        break;
                    }
                }
                return configOptions;
            }

            case "vtbls":
            {
                switch (configSwitchValue)
                {
                    case "explicit":
                    {
                        configOptions |= GenerateExplicitVtbls;
                        configOptions &= ~GenerateTrimmableVtbls;
                        break;
                    }

                    case "" or "implicit":
                    {
                        configOptions &= ~(GenerateExplicitVtbls | GenerateTrimmableVtbls);
                        break;
                    }

                    case "trimmable":
                    {
                        configOptions |= GenerateTrimmableVtbls;
                        configOptions &= ~GenerateExplicitVtbls;
                        break;
                    }

                    default:
                    {
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized vtbls value: {configSwitchValue}. Expected 'explicit', 'implicit', or 'trimmable'."));
                        break;
                    }
                }
                return configOptions;
            }

            case "generate-generated-code":
            {
                switch (configSwitchValue)
                {
                    case "" or "assembly":
                    {
                        configOptions &= ~(GenerateGeneratedCodeAttributeAsType | ExcludeGeneratedCodeAttribute);
                        break;
                    }

                    case "type":
                    {
                        configOptions |= GenerateGeneratedCodeAttributeAsType;
                        configOptions &= ~ExcludeGeneratedCodeAttribute;
                        break;
                    }

                    case "none":
                    {
                        configOptions |= ExcludeGeneratedCodeAttribute;
                        configOptions &= ~GenerateGeneratedCodeAttributeAsType;
                        break;
                    }

                    default:
                    {
                        diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized generate-generated-code value: {configSwitchValue}. Expected 'assembly', 'type', or 'none'."));
                        break;
                    }
                }
                return configOptions;
            }

            default:
            {
                if (s_booleanConfigSwitches.TryGetValue(configSwitch, out var boolSwitch))
                {
                    if (TryParseConfigBool(configSwitch, configSwitchValue, diagnostics, out var enable))
                    {
                        // `Inverted` flags record an opt-out, so enabling the feature clears them.
                        if (boolSwitch.Inverted ? !enable : enable)
                        {
                            configOptions |= boolSwitch.Flag;
                        }
                        else
                        {
                            configOptions &= ~boolSwitch.Flag;
                        }
                    }
                }
                else
                {
                    diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized config switch: {configSwitch}."));
                }
                return configOptions;
            }
        }
    }

    private static bool TryParseConfigBool(string configSwitch, string configSwitchValue, List<Diagnostic> diagnostics, out bool result)
    {
        switch (configSwitchValue)
        {
            case "" or "true":
            {
                result = true;
                return true;
            }

            case "false":
            {
                result = false;
                return true;
            }

            default:
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Unrecognized value '{configSwitchValue}' for config switch '{configSwitch}'. Expected 'true' or 'false'."));
                result = false;
                return false;
            }
        }
    }


    private static void ParseKeyValuePairs(IEnumerable<string> keyValuePairs, List<Diagnostic> diagnostics, out Dictionary<string, string> result)
    {
        result = [];

        foreach (var keyValuePair in keyValuePairs)
        {
            var parts = keyValuePair.Split('=', 2);

            if (parts.Length < 2)
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Invalid key/value pair argument: {keyValuePair}. Expected 'name=value'"));
                continue;
            }

            var key = parts[0].TrimEnd();

            if (result.TryGetValue(key, out var value))
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"A key with the given name already exists: {key}. Existing: {value}"));
                continue;
            }

            result.Add(key, parts[1].TrimStart());
        }
    }

    private static void ParseKeyValuePairs(IEnumerable<string> keyValuePairs, List<Diagnostic> diagnostics, out Dictionary<string, AccessSpecifier> result)
    {
        result = [];

        foreach (var keyValuePair in keyValuePairs)
        {
            var parts = keyValuePair.Split('=');

            if (parts.Length != 2)
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Invalid key/value pair argument: {keyValuePair}. Expected 'name=value'"));
                continue;
            }

            var key = parts[0].TrimEnd();

            if (result.TryGetValue(key, out var value))
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"A key with the given name already exists: {key}. Existing: {value}"));
                continue;
            }

            result.Add(key, PInvokeGeneratorConfiguration.ConvertStringToAccessSpecifier(parts[1].TrimStart()));
        }
    }

    private static void ParseKeyValuePairs(IEnumerable<string> keyValuePairs, List<Diagnostic> diagnostics, out Dictionary<string, Guid> result)
    {
        result = [];

        foreach (var keyValuePair in keyValuePairs)
        {
            var parts = keyValuePair.Split('=');

            if (parts.Length != 2)
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Invalid key/value pair argument: {keyValuePair}. Expected 'name=value'"));
                continue;
            }

            var key = parts[0].TrimEnd();

            if (result.TryGetValue(key, out var value))
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"A key with the given name already exists: {key}. Existing: {value}"));
                continue;
            }

            if (!Guid.TryParse(parts[1].TrimStart(), out var guid))
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Failed to parse guid: {parts[1]}"));
                continue;
            }

            result.Add(key, guid);
        }
    }

    private static void ParseKeyValuePairs(IEnumerable<string> keyValuePairs, List<Diagnostic> diagnostics, out Dictionary<string, (string, PInvokeGeneratorTransparentStructKind)> result)
    {
        result = [];

        foreach (var keyValuePair in keyValuePairs)
        {
            var parts = keyValuePair.Split('=');

            if (parts.Length != 2)
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Invalid key/value pair argument: {keyValuePair}. Expected 'name=value' or 'name=value;kind'"));
                continue;
            }

            var key = parts[0].TrimEnd();

            if (result.TryGetValue(key, out var value))
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"A key with the given name already exists: {key}. Existing: {value}"));
                continue;
            }

            parts = parts[1].Split(';');

            if (parts.Length == 1)
            {
                result.Add(key, (parts[0], PInvokeGeneratorTransparentStructKind.Unknown));
            }
            else if ((parts.Length == 2) && Enum.TryParse<PInvokeGeneratorTransparentStructKind>(parts[1], out var transparentStructKind))
            {
                result.Add(key, (parts[0], transparentStructKind));
            }
            else
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Invalid key/value pair argument: {keyValuePair}. Expected 'name=value' or 'name=value;kind'"));
                continue;
            }
        }
    }

    private static void ParseKeyValuePairs(IEnumerable<string> keyValuePairs, List<Diagnostic> diagnostics, out Dictionary<string, IReadOnlyList<string>> result)
    {
        result = [];

        foreach (var keyValuePair in keyValuePairs)
        {
            var parts = keyValuePair.Split('=');

            if (parts.Length != 2)
            {
                diagnostics.Add(new Diagnostic(DiagnosticLevel.Error, $"Invalid key/value pair argument: {keyValuePair}. Expected 'name=value'"));
                continue;
            }

            var key = parts[0].TrimEnd();

            if (!result.TryGetValue(key, out var value))
            {
                value = new List<string>();
                result.Add(key, value);
            }

            var list = (List<string>)value;
            list.Add(parts[1].TrimStart());
        }
    }
}
