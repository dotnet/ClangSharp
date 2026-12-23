using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct MyStructA
    {
        public void** lpVtbl;

        public unsafe void MyMethod()
        {
            unsafe
            {
                ((delegate* unmanaged[Thiscall]<MyStructA*, void>)(lpVtbl[0]))((MyStructA*)Unsafe.AsPointer(ref this));
            }
        }
    }

    [NativeTypeName("struct MyStructB : MyStructA")]
    public partial struct MyStructB
    {
        public void** lpVtbl;

        public unsafe void MyMethod()
        {
            unsafe
            {
                ((delegate* unmanaged[Thiscall]<MyStructB*, void>)(lpVtbl[0]))((MyStructB*)Unsafe.AsPointer(ref this));
            }
        }
    }

    public static partial class Methods
    {
        public static MyStructB* MyFunction(MyStructA* input)
        {
            return (MyStructB*)(input);
        }
    }
}
