namespace ClangSharp.Test
{
    public static partial class Methods
    {
        public static int MyFunction(int* value)
        {
            unsafe
            {
                return *value;
            }
        }
    }
}
