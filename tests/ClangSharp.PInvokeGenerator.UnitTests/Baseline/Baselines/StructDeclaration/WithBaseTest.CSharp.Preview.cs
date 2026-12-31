using System.Runtime.CompilerServices;

namespace ClangSharp.Test
{
    public partial struct IThing : IThing.Interface
    {
        public void** lpVtbl;

        public unsafe int DoWork()
        {
            unsafe
            {
                return ((delegate* unmanaged[Thiscall]<IThing*, int>)(lpVtbl[0]))((IThing*)Unsafe.AsPointer(ref this));
            }
        }

        public interface Interface : INativeGuid
        {
            unsafe int DoWork();
        }
    }

    public partial struct PlainThing : IDisposable
    {
        public int value;
    }
}
