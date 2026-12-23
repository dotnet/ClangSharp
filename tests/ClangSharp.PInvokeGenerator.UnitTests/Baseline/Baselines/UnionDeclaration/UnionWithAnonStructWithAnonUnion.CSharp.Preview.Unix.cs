using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct _MY_UNION
    {
        [FieldOffset(0)]
        [NativeTypeName("long[2]")]
        public unsafe _AsArray_e__FixedBuffer AsArray;

        [FieldOffset(0)]
        [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L4_C5")]
        public unsafe _Anonymous_e__Struct Anonymous;

        [UnscopedRef]
        public ref nint First
        {
            get
            {
                return ref Anonymous.First;
            }
        }

        [UnscopedRef]
        public unsafe ref _Anonymous_e__Struct._Anonymous_e__Union._A_e__Struct A
        {
            get
            {
                unsafe
                {
                    return ref Anonymous.Anonymous.A;
                }
            }
        }

        [UnscopedRef]
        public unsafe ref _Anonymous_e__Struct._Anonymous_e__Union._B_e__Struct B
        {
            get
            {
                unsafe
                {
                    return ref Anonymous.Anonymous.B;
                }
            }
        }

        public partial struct _Anonymous_e__Struct
        {
            [NativeTypeName("long")]
            public nint First;

            [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L7_C9")]
            public _Anonymous_e__Union Anonymous;

            [StructLayout(LayoutKind.Explicit)]
            public partial struct _Anonymous_e__Union
            {
                [FieldOffset(0)]
                [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L9_C13")]
                public unsafe _A_e__Struct A;

                [FieldOffset(0)]
                [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L14_C13")]
                public unsafe _B_e__Struct B;

                public partial struct _A_e__Struct
                {
                    [NativeTypeName("long")]
                    public nint Second;
                }

                public partial struct _B_e__Struct
                {
                    [NativeTypeName("long")]
                    public nint Second;
                }
            }
        }

        [InlineArray(2)]
        public partial struct _AsArray_e__FixedBuffer
        {
            public nint e0;
        }
    }
}
