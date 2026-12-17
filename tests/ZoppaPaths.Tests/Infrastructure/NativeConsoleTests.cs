using System;
using System.Runtime.InteropServices;
using Xunit;
using ZoppaPaths.Infrastructure;

namespace ZoppaPaths.Tests
{
    public sealed class NativeConsoleTests
    {
        [Fact]
        public void WriteConsoleInput_UsesUnicodeEntryPoint()
        {
            var method = typeof(NativeConsole).GetMethod(nameof(NativeConsole.WriteConsoleInput));
            var attr = (DllImportAttribute)Attribute.GetCustomAttribute(method, typeof(DllImportAttribute));
            Assert.NotNull(attr);
            Assert.Equal("WriteConsoleInputW", attr.EntryPoint);
            Assert.True(attr.ExactSpelling);
            Assert.True(attr.SetLastError);
        }

        [Fact]
        public void InputRecords_HaveNativeLayout()
        {
            Assert.Equal(16, Marshal.SizeOf(typeof(NativeConsole.KEY_EVENT_RECORD)));
            Assert.Equal(10, Marshal.OffsetOf(typeof(NativeConsole.KEY_EVENT_RECORD), "UnicodeChar").ToInt32());
            Assert.Equal(20, Marshal.SizeOf(typeof(NativeConsole.INPUT_RECORD)));
            Assert.Equal(4, Marshal.OffsetOf(typeof(NativeConsole.INPUT_RECORD), "KeyEvent").ToInt32());
        }
    }
}
