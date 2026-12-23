using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        public void** lpVtbl;

        public unsafe int GetType(int obj)
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<MyStruct*, int, int>)(lpVtbl[0]))((MyStruct*)Unsafe.AsPointer(ref this), obj);
            }
        }

        public new unsafe int GetType()
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<MyStruct*, int>)(lpVtbl[1]))((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }

        public unsafe int GetType(int objA, int objB)
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<MyStruct*, int, int, int>)(lpVtbl[2]))((MyStruct*)Unsafe.AsPointer(ref this), objA, objB);
            }
        }
    }
}
