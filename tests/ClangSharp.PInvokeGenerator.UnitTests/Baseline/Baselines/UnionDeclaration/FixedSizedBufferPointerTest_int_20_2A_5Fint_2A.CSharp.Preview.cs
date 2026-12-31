using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        [NativeTypeName("int *[3]")]
        public unsafe _c_e__FixedBuffer c;

        public partial struct _c_e__FixedBuffer
        {
            public int* e0;
            public int* e1;
            public int* e2;

            public ref int* this[int index]
            {
                get
                {
                    unsafe
                    {
                        fixed (int** pThis = &e0)
                        {
                            return ref pThis[index];
                        }
                    }
                }
            }
        }
    }
}
