using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RamOccupier
{
    public static class Program
    {
        public static void Run()
        {
            bool firstInstance;
            using (var instance = new Mutex(true, @"Local\RamOccupier", out firstInstance))
            {
                if (!firstInstance)
                {
                    MessageBox.Show("RAM Occupier is already open.", "RAM Occupier");
                    return;
                }

                Application.EnableVisualStyles();
                using (var window = new OccupierWindow())
                    Application.Run(window);
            }
        }
    }

    internal sealed class OccupierWindow : Form
    {
        private const long GiB = 1024L * 1024 * 1024;
        private const int BlockSize = 32 * 1024 * 1024;

        private readonly Stack<IntPtr> blocks = new Stack<IntPtr>();
        private readonly NumericUpDown target = new NumericUpDown { Minimum = 1, Maximum = 95, Value = 90, Width = 60 };
        private readonly Label usage = new Label { AutoSize = true };
        private readonly Label allocation = new Label { AutoSize = true };
        private readonly Label status = new Label { AutoSize = true, Text = "Ready" };
        private readonly ProgressBar meter = new ProgressBar { Dock = DockStyle.Fill, Height = 18 };
        private readonly Button toggle = new Button { AutoSize = true, Text = "Start" };
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 150 };
        private bool running;

        internal OccupierWindow()
        {
            Text = "RAM Occupier";
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(440, 196);

            var controls = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            var targetLabel = new Label { AutoSize = true, Text = "Target RAM usage (%)", Margin = new Padding(0, 7, 4, 0) };
            controls.Controls.AddRange(new Control[] { targetLabel, target, toggle });

            var layout = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Padding = new Padding(16) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var control in new Control[] { usage, meter, allocation, controls, status })
            {
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                control.Margin = new Padding(0, 0, 0, 8);
                layout.Controls.Add(control);
            }
            Controls.Add(layout);
            AcceptButton = toggle;

            toggle.Click += (_, __) =>
            {
                if (running)
                    StopFilling("Stopped");
                else
                {
                    running = true;
                    toggle.Text = "Stop";
                }
                UpdateMemory();
            };
            timer.Tick += (_, __) => UpdateMemory();
            timer.Start();
            UpdateMemory();
        }

        private void UpdateMemory()
        {
            try
            {
                var memory = NativeMemory.ReadStatus();
                if (running)
                {
                    AdjustAllocation(memory);
                    memory = NativeMemory.ReadStatus();
                }

                meter.Value = (int)memory.Load;
                usage.Text = string.Format("System RAM  {0}% used  |  {1:F1} GiB available", memory.Load, (double)memory.AvailablePhysical / GiB);
                allocation.Text = string.Format("App allocation  {0:N0} MiB", (long)blocks.Count * BlockSize / (1024 * 1024));
            }
            catch (Win32Exception error)
            {
                StopFilling("Stopped after a Windows memory error");
                allocation.Text = "App allocation  0 MiB";
                timer.Stop();
                toggle.Enabled = false;
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void AdjustAllocation(NativeMemory.Status memory)
        {
            long total = (long)memory.TotalPhysical;
            long reserve = Math.Max(GiB, total * (100 - (int)target.Value) / 100);
            long physicalSlack = (long)memory.AvailablePhysical - reserve;
            long commitSlack = (long)memory.AvailableCommit - GiB;
            long slack = Math.Min(physicalSlack, commitSlack);

            if (slack < 0 && blocks.Count > 0)
            {
                long blocksToRelease = (-slack + BlockSize - 1) / BlockSize;
                ReleaseBlocks((int)Math.Min(blocks.Count, blocksToRelease));
                status.Text = "Released memory as usage rose";
            }
            // Keep an extra block of slack when growing to avoid frequent allocate/free cycles.
            else if (slack >= 2 * BlockSize && (long)(blocks.Count + 1) * BlockSize <= total - reserve)
            {
                blocks.Push(NativeMemory.Allocate(BlockSize));
                status.Text = "Filling spare RAM";
            }
            else
            {
                status.Text = commitSlack < 2 * BlockSize ? "Keeping space for Windows allocations" : "Holding at the current limit";
            }
        }

        private void StopFilling(string message)
        {
            running = false;
            ReleaseBlocks(blocks.Count);
            toggle.Text = "Start";
            status.Text = message;
        }

        private void ReleaseBlocks(int count)
        {
            for (int index = 0; index < count; index++)
            {
                NativeMemory.Release(blocks.Peek());
                blocks.Pop();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                ReleaseBlocks(blocks.Count);
            }
            base.Dispose(disposing);
        }
    }

    internal static class NativeMemory
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Status
        {
            internal uint Length;
            internal uint Load;
            internal ulong TotalPhysical;
            internal ulong AvailablePhysical;
            internal ulong TotalCommit;
            internal ulong AvailableCommit;
            internal ulong TotalVirtual;
            internal ulong AvailableVirtual;
            internal ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref Status status);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protection);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);

        internal static Status ReadStatus()
        {
            var status = new Status { Length = (uint)Marshal.SizeOf(typeof(Status)) };
            if (!GlobalMemoryStatusEx(ref status))
                throw new Win32Exception();
            return status;
        }

        internal static IntPtr Allocate(int size)
        {
            const uint reserveAndCommit = 0x3000;
            const uint readWrite = 0x04;
            var address = VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)size, reserveAndCommit, readWrite);
            if (address == IntPtr.Zero)
                throw new Win32Exception();

            // Writing each page brings it into physical memory on demand.
            int pageSize = Environment.SystemPageSize;
            for (int offset = 0; offset < size; offset += pageSize)
                Marshal.WriteByte(address, offset, 1);
            return address;
        }

        internal static void Release(IntPtr address)
        {
            const uint release = 0x8000;
            if (!VirtualFree(address, UIntPtr.Zero, release))
                throw new Win32Exception();
        }
    }
}
