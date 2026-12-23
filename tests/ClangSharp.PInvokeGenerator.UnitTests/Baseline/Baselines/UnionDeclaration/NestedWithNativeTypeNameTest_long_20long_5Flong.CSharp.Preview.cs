using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("long long")]
        public unsafe long r;

        [FieldOffset(0)]
        [NativeTypeName("long long")]
        public unsafe long g;

        [FieldOffset(0)]
        [NativeTypeName("long long")]
        public unsafe long b;

        [StructLayout(LayoutKind.Explicit)]
        public partial struct MyNestedUnion
        {
            [FieldOffset(0)]
            [NativeTypeName("long long")]
            public unsafe long r;

            [FieldOffset(0)]
            [NativeTypeName("long long")]
            public unsafe long g;

            [FieldOffset(0)]
            [NativeTypeName("long long")]
            public unsafe long b;

            [FieldOffset(0)]
            [NativeTypeName("long long")]
            public unsafe long a;
        }
    }
}
