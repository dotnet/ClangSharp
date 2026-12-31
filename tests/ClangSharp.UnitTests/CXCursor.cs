// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System.Collections.Generic;
using System.Linq;
using ClangSharp.Interop;
using NUnit.Framework;

namespace ClangSharp.UnitTests;

public class CXCursorTest : TranslationUnitTest
{
    [Test]
    public void AttrKindSpelling()
    {

        var inputContents =
    $$"""
    int theUniverseAndEverything ();
    int main () { return 0; }
    """;

        using var translationUnit = CreateTranslationUnit(inputContents);

        var functionDecls = translationUnit.TranslationUnitDecl.Decls.OfType<FunctionDecl>().ToList ();
        Assert.That (functionDecls.Count, Is.GreaterThan (0), "Function");
        foreach (var functionDecl in functionDecls) {
            Assert.That (functionDecl.Handle.AttrKindSpelling, Is.Not.Null.Or.Empty, "AttrKindSpelling");
        }
    }

    [Test]
    public void IsExternC()
    {
        var inputContents =
    $$"""
    extern "C" {
        int theUniverseAndEverything = 0;
        int hitchhike ();
    }
    """;

        using var translationUnit = CreateTranslationUnit(inputContents);

        var allDecls = new List<Decl>();
        allDecls.AddRange(translationUnit.TranslationUnitDecl.Decls);
        allDecls.AddRange(allDecls.OfType<LinkageSpecDecl>().SelectMany(v => v.Decls).ToList());

        var functionDecls = allDecls.OfType<FunctionDecl>().ToList();
        Assert.That(functionDecls.Count, Is.GreaterThan(0), "Function");
        foreach (var decl in functionDecls)
        {
            Assert.That(decl.IsExternC, Is.True, "IsExternC function");
        }

        var varDecls = allDecls.OfType<VarDecl>().ToList();
        Assert.That(varDecls.Count, Is.GreaterThan(0), "Var");
        foreach (var decl in varDecls)
        {
            Assert.That(decl.IsExternC, Is.True, "IsExternC var");
        }
    }

    [TestCase("x86_64-pc-windows-msvc", null, 4, -1, 4, -1)]
    [TestCase("x86_64-pc-windows-msvc", "-fclang-abi-compat=21", 4, 4, -1, -1)]
    [TestCase("x86_64-unknown-linux-gnu", null, 5, 5, -1, 4)]
    public void DestructorVtblIdx(string target, string? extraArg, long expectedVtblIdx, long expectedDeleting, long expectedVectorDeleting, long expectedComplete)
    {
        SkipUntilNativeRebuild();

        var inputContents = """
            struct S {
                virtual void A();
                virtual void B();
                virtual S& operator=(const S&);
                virtual operator int();
                virtual ~S();
            };
            """;

        string[] commandLineArgs = extraArg is null
            ? [.. DefaultClangCommandLineArgs, $"--target={target}"]
            : [.. DefaultClangCommandLineArgs, $"--target={target}", extraArg];

        using var translationUnit = CreateTranslationUnit(inputContents, commandLineArgs: commandLineArgs);

        var destructor = translationUnit.TranslationUnitDecl.Decls.OfType<CXXRecordDecl>().Single((recordDecl) => recordDecl.Name == "S").Destructor!;
        var handle = destructor.Handle;

        Assert.That(handle.VtblIdx, Is.EqualTo(expectedVtblIdx), "VtblIdx");
        Assert.That(clangsharp.Cursor_getDtorVtblIdx(handle, CX_DestructorType.Deleting), Is.EqualTo(expectedDeleting), "Deleting");
        Assert.That(clangsharp.Cursor_getDtorVtblIdx(handle, CX_DestructorType.VectorDeleting), Is.EqualTo(expectedVectorDeleting), "VectorDeleting");
        Assert.That(clangsharp.Cursor_getDtorVtblIdx(handle, CX_DestructorType.Complete), Is.EqualTo(expectedComplete), "Complete");
        Assert.That(clangsharp.Cursor_getDtorVtblIdx(handle, CX_DestructorType.Base), Is.EqualTo(-1), "Base");
    }
}
