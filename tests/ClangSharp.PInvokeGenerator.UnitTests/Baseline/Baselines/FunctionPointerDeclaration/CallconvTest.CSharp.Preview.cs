namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        [NativeTypeName("Callback")]
        public delegate* unmanaged[Stdcall]<void> _callback;
    }
}
