using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        public void** lpVtbl;

        public unsafe void MyVoidMethod()
        {
            unsafe
            {
                ((delegate* unmanaged[Thiscall]<MyStruct*, void>)(lpVtbl[0]))((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }

        [return: NativeTypeName("signed char")]
        public unsafe sbyte MyInt8Method()
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<MyStruct*, sbyte>)(lpVtbl[1]))((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }

        public unsafe int MyInt32Method()
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<MyStruct*, int>)(lpVtbl[2]))((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }

        public unsafe void* MyVoidStarMethod()
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<MyStruct*, void*>)(lpVtbl[3]))((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }
    }
}
