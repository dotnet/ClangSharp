// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using ClangSharp.Interop;
using static ClangSharp.Interop.CXDiagnosticSeverity;
using static ClangSharp.Interop.CXErrorCode;

namespace ClangSharp;

internal static class Program
{
    private const string Description = "ClangSharp P/Invoke Binding Generator";

    // The clang release the tool targets, tracked via the assembly version (major.minor.build)
    // so it stays in sync with VersionPrefix and matches the clang/clangsharp lines below it.
    private static readonly string Version = GetVersion();

    public static int Main(params string[] args)
    {
        var commandLine = PInvokeGeneratorCommandLine.Parse(args);

        if (commandLine.IsHelpRequested)
        {
            PInvokeGeneratorCommandLine.WriteHelp(Console.Out);
            return 0;
        }

        if (commandLine.IsVersionRequested)
        {
            Console.WriteLine($"{Description} version {Version}");
            Console.WriteLine($"  {clang.getClangVersion()}");
            Console.WriteLine($"  {clangsharp.getVersion()}");
            return 0;
        }

        if (commandLine.IsConfigHelpRequested)
        {
            PInvokeGeneratorCommandLine.WriteConfigHelp(Console.Out);
            return -1;
        }

        foreach (var diagnostic in commandLine.ParseDiagnostics)
        {
            if (diagnostic.Level == DiagnosticLevel.Warning)
            {
                Console.Error.WriteLine(diagnostic);
            }
        }

        if (!commandLine.IsSuccessful)
        {
            var firstFile = commandLine.Files.Count == 0 ? "" : commandLine.Files[0];
            Console.Error.WriteLine($"Error in args for '{firstFile}'");

            foreach (var diagnostic in commandLine.ParseDiagnostics)
            {
                if (diagnostic.Level == DiagnosticLevel.Error)
                {
                    Console.Error.WriteLine(diagnostic);
                }
            }

            Console.Error.WriteLine();
            PInvokeGeneratorCommandLine.WriteHelp(Console.Out);
            return -1;
        }

        var clangCommandLineArgs = commandLine.ClangCommandLineArgs.ToArray();
        var translationFlags = commandLine.TranslationFlags;
        var exitCode = 0;

        using (var pinvokeGenerator = new PInvokeGenerator(commandLine.Configuration))
        {
            foreach (var file in commandLine.Files)
            {
                var filePath = Path.Combine(commandLine.FileDirectory, file);

                var translationUnitError = CXTranslationUnit.TryParse(pinvokeGenerator.IndexHandle, filePath, clangCommandLineArgs, [], translationFlags, out var handle);
                var skipProcessing = false;

                if (translationUnitError != CXError_Success)
                {
                    Console.WriteLine($"Error: Parsing failed for '{filePath}' due to '{translationUnitError}'.");
                    skipProcessing = true;
                }
                else if (handle.NumDiagnostics != 0)
                {
                    Console.WriteLine($"Diagnostics for '{filePath}':");

                    for (uint i = 0; i < handle.NumDiagnostics; ++i)
                    {
                        using var diagnostic = handle.GetDiagnostic(i);

                        Console.Write("    ");
                        Console.WriteLine(diagnostic.Format(CXDiagnostic.DefaultDisplayOptions).ToString());

                        skipProcessing |= diagnostic.Severity == CXDiagnostic_Error;
                        skipProcessing |= diagnostic.Severity == CXDiagnostic_Fatal;
                    }
                }

                if (skipProcessing)
                {
                    Console.WriteLine($"Skipping '{filePath}' due to one or more errors listed above.");
                    Console.WriteLine("");

                    exitCode = -1;
                    continue;
                }

#pragma warning disable CA1031 // Do not catch general exception types

                try
                {
                    using var translationUnit = TranslationUnit.GetOrCreate(handle);
                    Debug.Assert(translationUnit is not null);

                    Console.WriteLine($"Processing '{filePath}'");
                    pinvokeGenerator.GenerateBindings(translationUnit, filePath, clangCommandLineArgs, translationFlags);
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.ToString());
                }

#pragma warning restore CA1031 // Do not catch general exception types
            }

            if (pinvokeGenerator.Diagnostics.Count != 0)
            {
                Console.WriteLine($"Diagnostics for binding generation of {pinvokeGenerator.FilePath}:");

                foreach (var diagnostic in pinvokeGenerator.Diagnostics)
                {
                    Console.Write("    ");
                    Console.WriteLine(diagnostic.ToString());

                    if (diagnostic.Level == DiagnosticLevel.Warning)
                    {
                        if (exitCode >= 0)
                        {
                            exitCode++;
                        }
                    }
                    else if (diagnostic.Level == DiagnosticLevel.Error)
                    {
                        if (exitCode >= 0)
                        {
                            exitCode = -1;
                        }
                        else
                        {
                            exitCode--;
                        }
                    }
                }
            }
        }

        return exitCode;
    }

    private static string GetVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return (version is not null) ? $"{version.Major}.{version.Minor}.{version.Build}" : "";
    }
}
