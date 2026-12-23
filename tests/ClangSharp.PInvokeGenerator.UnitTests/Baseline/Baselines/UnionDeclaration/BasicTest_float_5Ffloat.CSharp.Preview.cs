using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe float r;

        [FieldOffset(0)]
        public unsafe float g;

        [FieldOffset(0)]
        public unsafe float b;
    }
}
