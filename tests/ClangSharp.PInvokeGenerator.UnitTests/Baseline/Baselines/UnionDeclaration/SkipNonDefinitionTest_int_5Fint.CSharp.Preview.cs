using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe int r;

        [FieldOffset(0)]
        public unsafe int g;

        [FieldOffset(0)]
        public unsafe int b;
    }
}
