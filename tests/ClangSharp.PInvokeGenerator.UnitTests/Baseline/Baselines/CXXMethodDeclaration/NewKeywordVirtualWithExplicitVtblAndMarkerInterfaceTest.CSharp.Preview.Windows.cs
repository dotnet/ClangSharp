using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct : MyStruct.Interface
    {
        public Vtbl<MyStruct>* lpVtbl;

        public unsafe int GetType(int objA, int objB)
        {
            unsafe
            {
                return lpVtbl->GetType((MyStruct*)Unsafe.AsPointer(ref this), objA, objB);
            }
        }

        public new unsafe int GetType()
        {
            unsafe
            {
                return lpVtbl->GetType1((MyStruct*)Unsafe.AsPointer(ref this));
            }
        }

        public unsafe int GetType(int obj)
        {
            unsafe
            {
                return lpVtbl->GetType2((MyStruct*)Unsafe.AsPointer(ref this), obj);
            }
        }

        public interface Interface
        {
            unsafe int GetType(int objA, int objB);

            unsafe int GetType();

            unsafe int GetType(int obj);
        }

        public partial struct Vtbl<TSelf>
            where TSelf : unmanaged, Interface
        {
            [NativeTypeName("int (int, int)")]
            public new delegate* unmanaged[Thiscall]<TSelf*, int, int, int> GetType;

            [NativeTypeName("int ()")]
            public delegate* unmanaged[Thiscall]<TSelf*, int> GetType1;

            [NativeTypeName("int (int)")]
            public delegate* unmanaged[Thiscall]<TSelf*, int, int> GetType2;
        }
    }
}
