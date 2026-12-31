namespace ClangSharp.Test
{
    public static partial class Methods
    {
        public static int MyFunction(int* pData, int index)
        {
            unsafe
            {
                return pData[index];
            }
        }
    }
}
