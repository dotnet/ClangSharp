using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("bool")]
        public unsafe byte r;

        [FieldOffset(0)]
        [NativeTypeName("bool")]
        public unsafe byte g;

        [FieldOffset(0)]
        [NativeTypeName("bool")]
        public unsafe byte b;
    }
}
