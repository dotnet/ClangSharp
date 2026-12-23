using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct example_s
    {
        [FieldOffset(0)]
        [NativeTypeName("example_t *")]
        public unsafe example_s* next;

        [FieldOffset(0)]
        public unsafe void* data;
    }
}
