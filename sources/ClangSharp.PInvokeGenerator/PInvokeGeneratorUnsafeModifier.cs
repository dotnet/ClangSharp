// Copyright (c) .NET Foundation and Contributors. All Rights Reserved. Licensed under the MIT License (MIT). See License.md in the repository root for more information.

namespace ClangSharp;

/// <summary>Explicit memory safety modifiers for generated declarations.</summary>
public enum PInvokeGeneratorUnsafeModifier
{
    None = 0,
    Safe = 1,
    Unsafe = 2,
}
