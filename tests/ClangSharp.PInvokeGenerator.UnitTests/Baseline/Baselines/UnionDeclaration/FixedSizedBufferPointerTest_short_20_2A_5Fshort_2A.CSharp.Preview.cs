using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("short *[3]")]
        public unsafe _c_e__FixedBuffer c;

        public partial struct _c_e__FixedBuffer
        {
            public short* e0;
            public short* e1;
            public short* e2;

            public ref short* this[int index]
            {
                get
                {
                    unsafe
                    {
                        fixed (short** pThis = &e0)
                        {
                            return ref pThis[index];
                        }
                    }
                }
            }
        }
    }
}
