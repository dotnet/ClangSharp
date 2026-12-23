using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public new unsafe int Equals;

        [FieldOffset(0)]
        public unsafe int Dispose;

        [FieldOffset(0)]
        public new unsafe int GetHashCode;

        [FieldOffset(0)]
        public new unsafe int GetType;

        [FieldOffset(0)]
        public new unsafe int MemberwiseClone;

        [FieldOffset(0)]
        public new unsafe int ReferenceEquals;

        [FieldOffset(0)]
        public new unsafe int ToString;
    }
}
