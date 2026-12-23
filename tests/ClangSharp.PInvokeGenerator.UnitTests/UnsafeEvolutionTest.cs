// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using static ClangSharp.PInvokeGeneratorConfigurationOptions;

namespace ClangSharp.UnitTests;

[TestFixture]
public sealed class UnsafeEvolutionTest : PInvokeGeneratorTest
{
    private const string Input = """
        union MyUnion { int integer; float floating; unsigned bits : 3; };
        #pragma pack(push, 1)
        struct Packed { char a; int b; };
        #pragma pack(pop)
        struct Plain { int value; };
        struct Pointer { int* p; };
        extern "C" int Process(int* data);
        extern "C" int GetVersion();
        inline int Deref(int* data) { return *data; }
        """;

    private static Task<string> Generate(PInvokeGeneratorConfigurationOptions options, PInvokeGeneratorOutputMode mode = PInvokeGeneratorOutputMode.CSharp, IReadOnlyDictionary<string, PInvokeGeneratorUnsafeModifier>? modifiers = null, string input = Input, string language = "c++", string[]? args = null)
        => GenerateBindingsAsync(input, mode, options, excludedNames: null, remappedNames: null, withAccessSpecifiers: null,
            withAttributes: null, withCallConvs: null, withClasses: null, withLibraryPaths: null, withNamespaces: null,
            withSetLastErrors: null, withTransparentStructs: null, withTypes: null, withUsings: null, withPackings: null,
            expectedDiagnostics: null, libraryPath: DefaultLibraryPath, commandLineArgs: args, language: language,
            languageStandard: DefaultCppStandard, withModifiers: modifiers);

    [TestCase(None, false)]
    [TestCase(GenerateCompatibleCode, false)]
    [TestCase(GenerateLatestCode, false)]
    [TestCase(GenerateLatestCode | GenerateUnsafeEvolution, true)]
    [TestCase(GenerateLatestCode | ExcludeUnsafeEvolution, false)]
    [TestCase(GeneratePreviewCode, true)]
    [TestCase(GeneratePreviewCode | GenerateUnsafeEvolution, true)]
    [TestCase(GeneratePreviewCode | ExcludeUnsafeEvolution, false)]
    public void DefaultsAndOverrides(PInvokeGeneratorConfigurationOptions options, bool expected)
    {
        var config = new PInvokeGeneratorConfiguration("c++", DefaultCppStandard, "Test", Path.GetRandomFileName(), null, PInvokeGeneratorOutputMode.CSharp, options);
        Assert.That(config.GenerateUnsafeEvolution, Is.EqualTo(expected));
    }

    [Test]
    public void InvalidCombinationsAreRejected()
    {
        _ = Assert.Throws<ArgumentException>(() => new PInvokeGeneratorConfiguration("c++", DefaultCppStandard, "Test", Path.GetRandomFileName(), null, PInvokeGeneratorOutputMode.CSharp, GenerateUnsafeEvolution));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new PInvokeGeneratorConfiguration("c++", DefaultCppStandard, "Test", Path.GetRandomFileName(), null, PInvokeGeneratorOutputMode.CSharp, GeneratePreviewCode | GenerateUnsafeEvolution | ExcludeUnsafeEvolution));
    }

    [Test]
    public async Task EmitsDefaultAndOverriddenModifiers()
    {
        var modifiers = new Dictionary<string, PInvokeGeneratorUnsafeModifier> {
            ["*"] = PInvokeGeneratorUnsafeModifier.Unsafe,
            ["MyUnion"] = PInvokeGeneratorUnsafeModifier.Safe,
            ["MyUnion.floating"] = PInvokeGeneratorUnsafeModifier.Unsafe,
            ["GetVersion"] = PInvokeGeneratorUnsafeModifier.Safe,
            ["Plain.value"] = PInvokeGeneratorUnsafeModifier.Safe,
            ["Deref"] = PInvokeGeneratorUnsafeModifier.Safe,
        };
        var actual = await Generate(GenerateLatestCode | GenerateUnsafeEvolution, modifiers: modifiers).ConfigureAwait(false);
        Assert.That(actual, Does.Contain("public safe int integer;"));
        Assert.That(actual, Does.Contain("public unsafe float floating;"));
        Assert.That(actual, Does.Contain("public unsafe sbyte a;").Or.Contain("public unsafe byte a;"));
        Assert.That(actual, Does.Contain("public safe int value;"));
        Assert.That(actual, Does.Contain("extern unsafe int Process(int* data)"));
        Assert.That(actual, Does.Contain("extern safe int GetVersion()"));
        Assert.That(actual, Does.Contain("static safe int Deref(int* data)"));
        Assert.That(actual, Does.Contain("unsafe\n"));
        Assert.That(actual, Does.Not.Contain("unsafe partial struct"));
        Assert.That(actual, Does.Not.Contain("unsafe partial class"));
    }

    [Test]
    public async Task PreviewDefaultsToUnsafeForImportsAndUnionFields()
    {
        var actual = await Generate(GeneratePreviewCode).ConfigureAwait(false);
        Assert.That(actual, Does.Contain("public unsafe int integer;"));
        Assert.That(actual, Does.Contain("public unsafe uint bits"));
        Assert.That(actual, Does.Contain("extern unsafe int Process(int* data)"));
        Assert.That(actual, Does.Contain("static int Deref(int* data)"));
    }

    [Test]
    public async Task GeneratedSpanHelpersDoNotRequireUnsafe()
    {
        var actual = await Generate(GeneratePreviewCode, input: """
            struct Item { int value; };
            struct Holder { Item items[1]; };
            """).ConfigureAwait(false);

        Assert.That(actual, Does.Contain("Span<Item> AsSpan("));
        Assert.That(actual, Does.Not.Contain("unsafe Span<Item> AsSpan("));
    }

    [Test]
    public async Task BodiesTrackUnsafeOperationsAndOverrides()
    {
        var safe = await Generate(GeneratePreviewCode, input: """
            extern "C" int GetValue();
            inline int Read() { return GetValue(); }
            """, modifiers: new Dictionary<string, PInvokeGeneratorUnsafeModifier> {
                ["GetValue"] = PInvokeGeneratorUnsafeModifier.Safe,
            }).ConfigureAwait(false);
        var unsafeCall = await Generate(GeneratePreviewCode, input: """
            extern "C" int GetValue();
            inline int Read() { return GetValue(); }
            """).ConfigureAwait(false);
        var functionPointer = await Generate(GeneratePreviewCode, input: """
            inline int Invoke(int (*callback)(int), int value) { return callback(value); }
            """).ConfigureAwait(false);
        var unionField = await Generate(GeneratePreviewCode, input: """
            union Value { int number; };
            inline int Read(Value value) { return value.number; }
            """).ConfigureAwait(false);

        Assert.That(safe, Does.Not.Contain("unsafe\n"));
        Assert.That(unsafeCall, Does.Contain("unsafe\n"));
        Assert.That(functionPointer, Does.Contain("unsafe\n"));
        Assert.That(unionField, Does.Contain("unsafe\n"));
    }

    [Test]
    public async Task BitFieldAccessorsOnlyWrapUnsafeAccesses()
    {
        var plain = await Generate(GeneratePreviewCode, input: "struct Bits { unsigned value : 3; };").ConfigureAwait(false);
        var union = await Generate(GeneratePreviewCode, input: "union Bits { unsigned value : 3; };").ConfigureAwait(false);

        Assert.That(plain, Does.Not.Contain("unsafe\n"));
        Assert.That(union, Does.Contain("unsafe\n"));
    }

    [Test]
    public async Task PointerSignaturesDoNotRequireUnsafeDeclarations()
    {
        const string input = """
            struct Pointer { int* value; };
            inline int* Identity(int* value) { return value; }
            inline int Read(int* value) { return *value; }
            """;

        var actual = await Generate(GeneratePreviewCode, input: input).ConfigureAwait(false);
        Assert.That(actual, Does.Contain("public int* value;"));
        Assert.That(actual, Does.Contain("static int* Identity(int* value)"));
        Assert.That(actual, Does.Contain("static int Read(int* value)"));
        Assert.That(actual, Does.Not.Contain("unsafe partial struct"));
        Assert.That(actual, Does.Not.Contain("unsafe partial class"));
        Assert.That(actual, Does.Contain("unsafe\n"));
    }

    [Test]
    public async Task DelegatesDoNotHaveUnsafeModifiers()
    {
        const string input = """
            typedef int (*Callback)(int*);
            struct Interface { virtual int Read(int* value) = 0; };
            """;

        var actual = await Generate(GeneratePreviewCode | GenerateMarkerInterfaces | ExcludeFnptrCodegen, input: input).ConfigureAwait(false);
        Assert.That(actual, Does.Contain("delegate int Callback(int*"));
        Assert.That(actual, Does.Not.Contain("unsafe delegate"));
        Assert.That(actual, Does.Contain("unsafe\n"));
    }

    [Test]
    public async Task ObjectiveCMessagesUseExplicitSafety()
    {
        const string input = """
            @protocol Sample
            - (int)count;
            - (void)reset;
            @property int value;
            @end
            """;
        var modifiers = new Dictionary<string, PInvokeGeneratorUnsafeModifier> { ["count"] = PInvokeGeneratorUnsafeModifier.Safe };
        var actual = await Generate(GeneratePreviewCode | GenerateObjectiveCBindings, modifiers: modifiers, input: input, language: "objective-c", args: ["-x", "objective-c", "-std=c17"]).ConfigureAwait(false);
        Assert.That(actual, Does.Contain("public safe int count() => unsafe("));
        Assert.That(actual, Does.Contain("public unsafe void reset()"));
        Assert.That(actual, Does.Contain("unsafe(ObjectiveC.sel_registerName("));
    }

    [Test]
    public async Task XmlCarriesModifiers()
    {
        var modifiers = new Dictionary<string, PInvokeGeneratorUnsafeModifier> { ["GetVersion"] = PInvokeGeneratorUnsafeModifier.Safe };
        var actual = await Generate(GeneratePreviewCode, PInvokeGeneratorOutputMode.Xml, modifiers).ConfigureAwait(false);
        Assert.That(actual, Does.Contain("name=\"GetVersion\""));
        Assert.That(actual, Does.Contain("safe=\"true\""));
        Assert.That(actual, Does.Contain("unsafe=\"true\""));
        Assert.That(actual, Does.Not.Contain("name=\"Pointer\" access=\"public\" unsafe=\"true\""));
    }

    [Test]
    public async Task OptOutPreservesLegacyOutput()
    {
        var legacy = await Generate(GenerateLatestCode).ConfigureAwait(false);
        var optedOut = await Generate(GeneratePreviewCode | ExcludeUnsafeEvolution).ConfigureAwait(false);
        Assert.That(optedOut, Is.EqualTo(legacy));
        Assert.That(legacy, Does.Not.Contain("extern unsafe"));
        Assert.That(legacy, Does.Contain("unsafe partial class"));
    }

    [Test]
    public void ModifiersRequireEnabledGenerationAndValidValues()
    {
        var config = new PInvokeGeneratorConfiguration("c++", DefaultCppStandard, "Test", Path.GetRandomFileName(), null, PInvokeGeneratorOutputMode.CSharp, None);
        _ = Assert.Throws<ArgumentException>(() => config.WithModifiers = new Dictionary<string, PInvokeGeneratorUnsafeModifier> { ["Foo"] = PInvokeGeneratorUnsafeModifier.Safe });
        var enabled = new PInvokeGeneratorConfiguration("c++", DefaultCppStandard, "Test", Path.GetRandomFileName(), null, PInvokeGeneratorOutputMode.CSharp, GeneratePreviewCode);
        _ = Assert.Throws<ArgumentException>(() => enabled.WithModifiers = new Dictionary<string, PInvokeGeneratorUnsafeModifier> { ["Foo"] = PInvokeGeneratorUnsafeModifier.None });
    }
}
