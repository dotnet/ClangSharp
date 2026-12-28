// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;

namespace ClangSharp.UnitTests;

[NonParallelizable]
public sealed class ProgramTests
{
    [TestCase("--help", 0, "")]
    [TestCase("--unknown", -1, "Error: Unrecognized command or argument '--unknown'.")]
    public void MainWritesHelpAndReturnsExitCode(string argument, int exitCode, string error)
    {
        var output = Console.Out;
        var errors = Console.Error;
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);

        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            Assert.That(Program.Main(argument), Is.EqualTo(exitCode));
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(errors);
        }

        Assert.That(stdout.ToString(), Does.Contain("ClangSharpPInvokeGenerator"));
        Assert.That(stderr.ToString(), string.IsNullOrEmpty(error) ? Is.Empty : Does.Contain(error));
    }
}
