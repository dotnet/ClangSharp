using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe byte r;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe byte g;

        [FieldOffset(0)]
        [NativeTypeName("MyTypedefAlias")]
        public unsafe byte b;
    }
}
