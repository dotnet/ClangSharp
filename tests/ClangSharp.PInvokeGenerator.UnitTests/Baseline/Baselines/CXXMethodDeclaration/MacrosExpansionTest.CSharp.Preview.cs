namespace ClangSharp.Test
{
    public partial struct context_t
    {
        [NativeTypeName("unsigned char *")]
        public byte* buf;

        public int size;
    }

    public static partial class Methods
    {
        public static int buf_close(void* pContext)
        {
            unsafe
            {
                ((context_t*)(pContext))->buf = null;
                return 0;
            }
        }
    }
}
