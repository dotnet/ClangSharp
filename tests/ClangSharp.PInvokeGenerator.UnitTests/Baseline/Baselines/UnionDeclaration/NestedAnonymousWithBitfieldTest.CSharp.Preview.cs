using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace ClangSharp.Test
{
    [StructLayout(LayoutKind.Explicit)]
    public partial struct MyUnion
    {
        [FieldOffset(0)]
        public unsafe int x;

        [FieldOffset(0)]
        public unsafe int y;

        [FieldOffset(0)]
        [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L6_C5")]
        public unsafe _Anonymous_e__Union Anonymous;

        [UnscopedRef]
        public unsafe ref int z
        {
            get
            {
                unsafe
                {
                    return ref Anonymous.z;
                }
            }
        }

        [UnscopedRef]
        public unsafe ref int w
        {
            get
            {
                unsafe
                {
                    return ref Anonymous.Anonymous1.w;
                }
            }
        }

        public unsafe int o0_b0_16
        {
            readonly get
            {
                unsafe
                {
                    return Anonymous.Anonymous1.o0_b0_16;
                }
            }

            set
            {
                unsafe
                {
                    Anonymous.Anonymous1.o0_b0_16 = value;
                }
            }
        }

        public unsafe int o0_b16_4
        {
            readonly get
            {
                unsafe
                {
                    return Anonymous.Anonymous1.o0_b16_4;
                }
            }

            set
            {
                unsafe
                {
                    Anonymous.Anonymous1.o0_b16_4 = value;
                }
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        public partial struct _Anonymous_e__Union
        {
            [FieldOffset(0)]
            public unsafe int z;

            [FieldOffset(0)]
            [NativeTypeName("__AnonymousRecord_ClangUnsavedFile_L10_C9")]
            public unsafe _Anonymous1_e__Union Anonymous1;

            [StructLayout(LayoutKind.Explicit)]
            public partial struct _Anonymous1_e__Union
            {
                [FieldOffset(0)]
                public unsafe int w;

                [FieldOffset(0)]
                public unsafe int _bitfield;

                [NativeTypeName("int : 16")]
                public unsafe int o0_b0_16
                {
                    readonly get
                    {
                        unsafe
                        {
                            return (_bitfield << 16) >> 16;
                        }
                    }

                    set
                    {
                        unsafe
                        {
                            _bitfield = (_bitfield & ~0xFFFF) | (value & 0xFFFF);
                        }
                    }
                }

                [NativeTypeName("int : 4")]
                public unsafe int o0_b16_4
                {
                    readonly get
                    {
                        unsafe
                        {
                            return (_bitfield << 12) >> 28;
                        }
                    }

                    set
                    {
                        unsafe
                        {
                            _bitfield = (_bitfield & ~(0xF << 16)) | ((value & 0xF) << 16);
                        }
                    }
                }
            }
        }
    }
}
