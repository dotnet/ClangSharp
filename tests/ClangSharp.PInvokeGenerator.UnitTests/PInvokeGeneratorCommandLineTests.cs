// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System.Linq;
using ClangSharp.Interop;
using NUnit.Framework;

namespace ClangSharp.UnitTests;

public sealed class PInvokeGeneratorCommandLineTests
{
    [Test]
    public void ParseBuildsConfigurationAndClangArguments()
    {
        var result = PInvokeGeneratorCommandLine.Parse("-f", "a.h", "-F", "src", "-n", "Example", "-o", "out.cs",
            "-x", "c", "-I", "inc", "-D", "DEBUG", "--generate", "macro-bindings", "--no-resource-directory-detection");

        Assert.That(result.ParseDiagnostics, Is.Empty);
        Assert.That(result.IsSuccessful, Is.True);
        Assert.That(result.Configuration!.DefaultNamespace, Is.EqualTo("Example"));
        Assert.That(result.Files.Single(), Is.EqualTo("a.h"));
        Assert.That(result.FileDirectory, Is.EqualTo("src"));
        Assert.That(result.ClangCommandLineArgs, Is.EqualTo((string[])["--language=c", "-Wno-pragma-once-outside-header", "--include-directory=inc", "--define-macro=DEBUG"]));
        Assert.That(result.TranslationFlags.HasFlag(CXTranslationUnit_Flags.CXTranslationUnit_DetailedPreprocessingRecord), Is.True);
    }

    [Test]
    public void ParseIsolatesDiagnosticsAndOptionsBetweenCalls()
    {
        var invalid = PInvokeGeneratorCommandLine.Parse("--unknown", "-f", "bad.h");
        var valid = PInvokeGeneratorCommandLine.Parse("-f", "good.h", "-n", "Example", "-o", "out.cs", "-c", "generate-guid-member", "--no-resource-directory-detection");

        Assert.That(invalid.IsSuccessful, Is.False);
        Assert.That(invalid.Configuration, Is.Null);
        Assert.That(invalid.ParseDiagnostics.Any(d => d.Level == DiagnosticLevel.Error && d.Message.Contains("--unknown", System.StringComparison.Ordinal)), Is.True);
        Assert.That(valid.IsSuccessful, Is.True);
        Assert.That(valid.Files.Single(), Is.EqualTo("good.h"));
        Assert.That(valid.ParseDiagnostics.Single().Level, Is.EqualTo(DiagnosticLevel.Warning));
    }

    [TestCase("--header-file", "missing-header-file.txt")]
    [TestCase("--with-transparent-struct", "Foo=int")]
    public void InvalidConfigurationReturnsParseDiagnostics(string option, string value)
    {
        var result = PInvokeGeneratorCommandLine.Parse("-f", "a.h", "-n", "Example", "-o", "out.cs", "--remap", "Foo=Bar", option, value);

        Assert.That(result.Configuration, Is.Null);
        Assert.That(result.ParseDiagnostics.Single().Level, Is.EqualTo(DiagnosticLevel.Error));
    }

    [Test]
    public void InformationalRequestsSkipConfigurationValidation()
    {
        var help = PInvokeGeneratorCommandLine.Parse("--help");
        var configHelp = PInvokeGeneratorCommandLine.Parse("--config", "help");
        var version = PInvokeGeneratorCommandLine.Parse("--version");

        Assert.That(help.IsHelpRequested, Is.True);
        Assert.That(configHelp.IsConfigHelpRequested, Is.True);
        Assert.That(version.IsVersionRequested, Is.True);

        foreach (var result in new[] { help, configHelp, version })
        {
            Assert.That(result.Configuration, Is.Null);
            Assert.That(result.ParseDiagnostics, Is.Empty);
        }
    }
}
