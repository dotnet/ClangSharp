using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("unsigned char")]
        public unsafe byte r;

        [FieldOffset(0)]
        [NativeTypeName("unsigned char")]
        public unsafe byte g;

        [FieldOffset(0)]
        [NativeTypeName("unsigned char")]
        public unsafe byte b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            [NativeTypeName("unsigned char")]
            public unsafe byte r;

            [FieldOffset(0)]
            [NativeTypeName("unsigned char")]
            public unsafe byte g;

            [FieldOffset(0)]
            [NativeTypeName("unsigned char")]
            public unsafe byte b;

            [FieldOffset(0)]
            [NativeTypeName("unsigned char")]
            public unsafe byte a;
        }
    }
}
