namespace ClangSharp.Test
{
    public partial struct WithDestructor
    {
        public int* data;

        public void Dispose()
        {
            if (data != null)
            {
                cxx_delete(data);
            }
        }
    }
}
