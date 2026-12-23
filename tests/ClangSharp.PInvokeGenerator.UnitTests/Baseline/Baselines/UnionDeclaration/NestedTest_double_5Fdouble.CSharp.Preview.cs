using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe double r;

        [FieldOffset(0)]
        public unsafe double g;

        [FieldOffset(0)]
        public unsafe double b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            public unsafe double r;

            [FieldOffset(0)]
            public unsafe double g;

            [FieldOffset(0)]
            public unsafe double b;

            [FieldOffset(0)]
            public unsafe double a;
        }
    }
}
