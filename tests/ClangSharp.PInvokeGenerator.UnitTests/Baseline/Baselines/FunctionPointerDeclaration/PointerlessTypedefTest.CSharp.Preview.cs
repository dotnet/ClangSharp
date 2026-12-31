namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        [NativeTypeName("Callback *")]
        public delegate* unmanaged[Cdecl]<void> _callback;
    }
}
