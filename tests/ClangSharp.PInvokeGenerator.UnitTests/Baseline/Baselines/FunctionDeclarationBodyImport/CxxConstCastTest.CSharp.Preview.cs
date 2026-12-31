namespace ClangSharp.Test
{
    public static partial class Methods
    {
        public static void* MyFunction([NativeTypeName("const void *")] void* input)
        {
            return input;
        }
    }
}
