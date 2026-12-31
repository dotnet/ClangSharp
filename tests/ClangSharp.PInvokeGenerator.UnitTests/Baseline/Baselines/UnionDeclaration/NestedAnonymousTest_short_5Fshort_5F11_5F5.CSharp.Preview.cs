using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        public short value;
    }

    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe short r;

        [FieldOffset(0)]
        public unsafe short g;

        [FieldOffset(0)]
        public unsafe short b;

        [FieldOffset(0)]
        [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L11_C5")]
        public unsafe _Anonymous_e__Union Anonymous;

        [UnscopedRef]
        public unsafe ref short a
        {
            get
            {
                unsafe
                {
                    return ref Anonymous.a;
                }
            }
        }

        [UnscopedRef]
        public unsafe ref MyStruct s
        {
            get
            {
                unsafe
                {
                    return ref Anonymous.s;
                }
            }
        }

        [UnscopedRef]
        public unsafe Span<short> buffer
        {
            get
            {
                unsafe
                {
                    return Anonymous.buffer;
                }
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        public partial struct _Anonymous_e__Union
        {
            [FieldOffset(0)]
            public unsafe short a;

            [FieldOffset(0)]
            public unsafe MyStruct s;

            [FieldOffset(0)]
            [NativeTypeName("short[4]")]
            public unsafe _buffer_e__FixedBuffer buffer;

            [InlineArray(4)]
            public partial struct _buffer_e__FixedBuffer
            {
                public short e0;
            }
        }
    }
}
