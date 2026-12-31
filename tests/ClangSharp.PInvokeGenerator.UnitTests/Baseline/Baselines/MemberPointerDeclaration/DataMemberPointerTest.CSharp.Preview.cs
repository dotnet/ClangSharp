namespace ClangSharp.Test
{
    public partial struct MyClass
    {
    }

    public partial struct MyStruct
    {
        [NativeTypeName("int MyClass::*")]
        public void* field;
    }
}
