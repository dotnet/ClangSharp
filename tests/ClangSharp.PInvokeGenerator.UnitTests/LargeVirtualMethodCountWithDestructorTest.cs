// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;

namespace ClangSharp.UnitTests;

[TestFixture]
public sealed class LargeVirtualMethodCountWithDestructorTest : PInvokeGeneratorTest
{
    [TestCase(190, false, 0, false)]
    [TestCase(191, false, 0, false)]
    [TestCase(192, false, 0, false)]
    [TestCase(191, true, 191, false)]
    [TestCase(191, true, 191, true)]
    public async Task GeneratesAllVirtualMethods(int methodCount, bool destructorLast, int expectedDestructorVtblIndex, bool useLegacyAbi)
    {
        SkipUntilNativeRebuild();

        var input = new StringBuilder("class Example { public:\n");

        if (!destructorLast)
        {
            _ = input.AppendLine("virtual ~Example() {}");
        }

        for (var i = 0; i < methodCount; i++)
        {
            _ = input.AppendLine(CultureInfo.InvariantCulture, $"virtual bool Method{i}() = 0;");
        }

        if (destructorLast)
        {
            _ = input.AppendLine("virtual ~Example() {}");
        }

        _ = input.AppendLine("};");

        var actual = await GenerateBindingsAsync(
            inputContents: input.ToString(),
            outputMode: PInvokeGeneratorOutputMode.CSharp,
            configOptions: PInvokeGeneratorConfigurationOptions.GenerateVtblIndexAttribute,
            excludedNames: null,
            remappedNames: null,
            withAccessSpecifiers: null,
            withAttributes: null,
            withCallConvs: null,
            withClasses: null,
            withLibraryPaths: null,
            withNamespaces: null,
            withSetLastErrors: null,
            withTransparentStructs: null,
            withTypes: null,
            withUsings: null,
            withPackings: null,
            expectedDiagnostics: null,
            libraryPath: DefaultLibraryPath,
            commandLineArgs: useLegacyAbi
                ? [.. DefaultCppClangCommandLineArgs, "--target=x86_64-pc-windows-msvc", "-fclang-abi-compat=21"]
                : [.. DefaultCppClangCommandLineArgs, "--target=x86_64-pc-windows-msvc"],
            language: "c++",
            languageStandard: DefaultCppStandard).ConfigureAwait(false);

        Assert.That(actual, Does.Contain("public void Dispose()"));
        Assert.That(
            Regex.IsMatch(actual, $@"\[VtblIndex\({expectedDestructorVtblIndex}\)\]\s+public void Dispose\(\)"),
            Is.True);

        for (var i = 0; i < methodCount; i++)
        {
            Assert.That(actual, Does.Contain($"public bool Method{i}()"));
        }
    }

    [Test]
    public async Task GeneratesVirtualBaseDestructor()
    {
        SkipUntilNativeRebuild();

        var actual = await GenerateBindingsAsync(
            inputContents: """
                struct Base {
                    virtual void Method();
                    virtual ~Base();
                };

                struct Derived : virtual Base {
                    ~Derived() override;
                };
                """,
            outputMode: PInvokeGeneratorOutputMode.CSharp,
            configOptions: PInvokeGeneratorConfigurationOptions.GenerateVtblIndexAttribute,
            excludedNames: null,
            remappedNames: null,
            withAccessSpecifiers: null,
            withAttributes: null,
            withCallConvs: null,
            withClasses: null,
            withLibraryPaths: null,
            withNamespaces: null,
            withSetLastErrors: null,
            withTransparentStructs: null,
            withTypes: null,
            withUsings: null,
            withPackings: null,
            expectedDiagnostics: [new Diagnostic(DiagnosticLevel.Warning, "Virtual inheritance is not currently modeled. The generated layout and vtable dispatch for this type may be incorrect.", "Line 6, Column 8 in ClangUnsavedFile.h")],
            libraryPath: DefaultLibraryPath,
            commandLineArgs: [.. DefaultCppClangCommandLineArgs, "--target=x86_64-pc-windows-msvc"],
            language: "c++",
            languageStandard: DefaultCppStandard).ConfigureAwait(false);

        Assert.That(actual, Does.Contain("public unsafe partial struct Derived"));
        Assert.That(
            Regex.IsMatch(actual, @"(?s)public unsafe partial struct Derived\b.*?\[VtblIndex\(1\)\]\s+public void Dispose\(\)"),
            Is.True);
    }
}
