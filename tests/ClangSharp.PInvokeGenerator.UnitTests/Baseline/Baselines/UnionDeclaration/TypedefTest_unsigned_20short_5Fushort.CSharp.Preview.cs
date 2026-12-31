using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe ushort r;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe ushort g;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe ushort b;
    }
}
