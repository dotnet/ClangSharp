namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        [NativeTypeName("float *[3]")]
        public _c_e__FixedBuffer c;

        public partial struct _c_e__FixedBuffer
        {
            public float* e0;
            public float* e1;
            public float* e2;

            public ref float* this[int index]
            {
                get
                {
                    unsafe
                    {
                        fixed (float** pThis = &e0)
                        {
                            return ref pThis[index];
                        }
                    }
                }
            }
        }
    }
}
