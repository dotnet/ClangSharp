using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe uint r;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe uint g;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe uint b;
    }
}
