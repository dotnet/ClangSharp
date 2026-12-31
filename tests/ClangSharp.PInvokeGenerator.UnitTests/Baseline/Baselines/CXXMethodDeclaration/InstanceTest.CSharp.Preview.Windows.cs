using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    public partial struct MyStruct
    {
        [DllImport("ClangSharpPInvokeGenerator", CallingConvention = CallingConvention.ThisCall, EntryPoint = "?MyVoidMethod@MyStruct@@QEAAXXZ", ExactSpelling = true)]
        public static extern unsafe void MyVoidMethod(MyStruct* pThis);

        public int MyInt32Method()
        {
            return 0;
        }

        public void* MyVoidStarMethod()
        {
            return null;
        }
    }
}
