using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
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
        [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L7_C5")]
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

        [StructLayout(LayoutKind.Explicit)]
        public partial struct _Anonymous_e__Union
        {
            [FieldOffset(0)]
            public unsafe double a;
        }
    }
}
