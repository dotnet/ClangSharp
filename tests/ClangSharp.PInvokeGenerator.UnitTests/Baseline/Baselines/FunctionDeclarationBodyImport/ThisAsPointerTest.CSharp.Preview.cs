using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct TestInterface_
    {
        [NativeTypeName("int (*)(MyStruct *)")]
        public delegate* unmanaged[Cdecl]<MyStruct_*, int> TestMethod;
    }

    public partial struct MyStruct_
    {
        [NativeTypeName("const struct TestInterface_ *")]
        public TestInterface_* functions;

        public int TestMethod()
        {
            unsafe
            {
                return functions->TestMethod((MyStruct_*)Unsafe.AsPointer(ref this));
            }
        }
    }
}
