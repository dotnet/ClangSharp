using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("unsigned int")]
        public unsafe uint r;

        [FieldOffset(0)]
        [NativeTypeName("unsigned int")]
        public unsafe uint g;

        [FieldOffset(0)]
        [NativeTypeName("unsigned int")]
        public unsafe uint b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            [NativeTypeName("unsigned int")]
            public unsafe uint r;

            [FieldOffset(0)]
            [NativeTypeName("unsigned int")]
            public unsafe uint g;

            [FieldOffset(0)]
            [NativeTypeName("unsigned int")]
            public unsafe uint b;

            [FieldOffset(0)]
            [NativeTypeName("unsigned int")]
            public unsafe uint a;
        }
    }
}
