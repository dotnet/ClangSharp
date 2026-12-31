using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        public double value;
    }

    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe double r;

        [FieldOffset(0)]
        public unsafe double g;

        [FieldOffset(0)]
        public unsafe double b;

        [FieldOffset(0)]
        [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L11_C5")]
        public unsafe _Anonymous_e__Union Anonymous;

        [UnscopedRef]
        public unsafe ref double a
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
        public unsafe Span<double> buffer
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
            public unsafe double a;

            [FieldOffset(0)]
            public unsafe MyStruct s;

            [FieldOffset(0)]
            [NativeTypeName("double[4]")]
            public unsafe _buffer_e__FixedBuffer buffer;

            [InlineArray(4)]
            public partial struct _buffer_e__FixedBuffer
            {
                public double e0;
            }
        }
    }
}
