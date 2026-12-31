using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct : MyStruct.Interface
    {
        public Vtbl<MyStruct>* lpVtbl;

        public unsafe int GetType(int obj)
        {
            unsafe
            {
                return lpVtbl->GetType((MyStruct*)Unsafe.AsPointer(ref this), obj);
            }
        }

        public new unsafe int GetType()
        {
            unsafe
            {
                return lpVtbl->GetType1((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }

        public unsafe int GetType(int objA, int objB)
        {
            unsafe
            {
                return lpVtbl->GetType2((MyStruct*)Unsafe.AsPointer(ref this), objA, objB);
            }
        }

        public interface Interface
        {
            unsafe int GetType(int obj);

            unsafe int GetType();

            unsafe int GetType(int objA, int objB);
        }

        public partial struct Vtbl<TSelf>
            where TSelf : unmanaged, Interface
        {
            [NativeTypeName("int (int)")]
            public new delegate* unmanaged[Thiscall]<TSelf*, int, int> GetType;

            [NativeTypeName("int ()")]
            public delegate* unmanaged[Thiscall]<TSelf*, int> GetType1;

            [NativeTypeName("int (int, int)")]
            public delegate* unmanaged[Thiscall]<TSelf*, int, int, int> GetType2;
        }
    }
}
