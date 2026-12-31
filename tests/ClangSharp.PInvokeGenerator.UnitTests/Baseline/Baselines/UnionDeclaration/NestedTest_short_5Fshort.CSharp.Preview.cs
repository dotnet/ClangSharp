using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe short r;

        [FieldOffset(0)]
        public unsafe short g;

        [FieldOffset(0)]
        public unsafe short b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            public unsafe short r;

            [FieldOffset(0)]
            public unsafe short g;

            [FieldOffset(0)]
            public unsafe short b;

            [FieldOffset(0)]
            public unsafe short a;
        }
    }
}
