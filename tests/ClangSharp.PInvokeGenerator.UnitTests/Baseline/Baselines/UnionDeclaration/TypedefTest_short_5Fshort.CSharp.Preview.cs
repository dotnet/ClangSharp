using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe short r;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe short g;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe short b;
    }
}
