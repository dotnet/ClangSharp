using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("unsigned short")]
        public unsafe ushort r;

        [FieldOffset(0)]
        [NativeTypeName("unsigned short")]
        public unsafe ushort g;

        [FieldOffset(0)]
        [NativeTypeName("unsigned short")]
        public unsafe ushort b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            [NativeTypeName("unsigned short")]
            public unsafe ushort r;

            [FieldOffset(0)]
            [NativeTypeName("unsigned short")]
            public unsafe ushort g;

            [FieldOffset(0)]
            [NativeTypeName("unsigned short")]
            public unsafe ushort b;

            [FieldOffset(0)]
            [NativeTypeName("unsigned short")]
            public unsafe ushort a;
        }
    }
}
