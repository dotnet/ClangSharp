using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe long r;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe long g;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe long b;
    }
}
