using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("signed char")]
        public unsafe sbyte r;

        [FieldOffset(0)]
        [NativeTypeName("signed char")]
        public unsafe sbyte g;

        [FieldOffset(0)]
        [NativeTypeName("signed char")]
        public unsafe sbyte b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            [NativeTypeName("signed char")]
            public unsafe sbyte r;

            [FieldOffset(0)]
            [NativeTypeName("signed char")]
            public unsafe sbyte g;

            [FieldOffset(0)]
            [NativeTypeName("signed char")]
            public unsafe sbyte b;

            [FieldOffset(0)]
            [NativeTypeName("signed char")]
            public unsafe sbyte a;
        }
    }
}
