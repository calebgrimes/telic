using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Telic
{
    /// <summary>
    /// A program that starts directly: no shell, no console window, an empty input, and its output in a file (a child of it can hold a pipe open).
    /// The .NET Process class cannot send the output to a file, and it does not know the children. So this calls Windows, and a job object holds the whole process tree.
    /// </summary>
    sealed class DirectRun : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct SECURITY_ATTRIBUTES { public int size; public IntPtr descriptor; public int inherit; }
        [StructLayout(LayoutKind.Sequential)] struct STARTUPINFO
        {
            public int size; public IntPtr reserved, desktop, title; public int x, y, w, h, cw, ch, fill, flags; public short show, extra; public IntPtr more, input, output, error;
        }
        [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr process, thread; public int pid, tid; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcess(string exe, StringBuilder line, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string folder, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, ref SECURITY_ATTRIBUTES sa, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObject(IntPtr sa, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint code);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        IntPtr job, process;

        /// <summary>It throws with the reason of Windows when the program does not start.</summary>
        public DirectRun(string exe, IEnumerable<string> args, string folder, string log)
        {
            var sa = new SECURITY_ATTRIBUTES { size = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)), inherit = 1 }; PROCESS_INFORMATION pi;
            using (var nul = CreateFile("NUL", 0x80000000, 3, ref sa, 3, 0, IntPtr.Zero))
            using (var o = new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete | FileShare.Inheritable))
            {
                var h = o.SafeFileHandle.DangerousGetHandle();
                var si = new STARTUPINFO { size = Marshal.SizeOf(typeof(STARTUPINFO)), flags = 0x100, input = nul.DangerousGetHandle(), output = h, error = h };      // STARTF_USESTDHANDLES
                job = CreateJobObject(IntPtr.Zero, null); if (job == IntPtr.Zero) throw new Win32Exception();
                // CREATE_NO_WINDOW | CREATE_SUSPENDED: it goes into the job before it can start a child.
                if (!CreateProcess(exe, new StringBuilder("\"" + exe + "\" " + Line(args)), IntPtr.Zero, IntPtr.Zero, true, 0x08000004, IntPtr.Zero, folder, ref si, out pi)) { var why = new Win32Exception(); Dispose(); throw why; }
            }
            process = pi.process;
            bool held = AssignProcessToJobObject(job, process); var bad = held ? null : new Win32Exception();
            if (held) ResumeThread(pi.thread); else TerminateProcess(process, 1);
            CloseHandle(pi.thread);
            if (!held) { Dispose(); throw bad; }
        }

        /// <summary>False when it still runs after this time.</summary>
        public bool Wait(int ms) { return WaitForSingleObject(process, (uint)ms) == 0; }
        /// <summary>End it, and every process that it started.</summary>
        public void Kill() { if (job != IntPtr.Zero) TerminateJobObject(job, 1); }
        public void Dispose() { if (process != IntPtr.Zero) CloseHandle(process); if (job != IntPtr.Zero) CloseHandle(job); process = job = IntPtr.Zero; }

        public static string Line(IEnumerable<string> args) { return string.Join(" ", args.Select(Quote).ToArray()); }

        /// <summary>One argument, so that CommandLineToArgvW gives back the same text: a quote gets a backslash, and the backslashes before a quote or at the end are doubled.</summary>
        static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return a;
            var sb = new StringBuilder("\""); int back = 0;
            foreach (char c in a)
            {
                if (c == '\\') { back++; continue; }
                sb.Append('\\', c == '"' ? 2 * back + 1 : back).Append(c); back = 0;
            }
            return sb.Append('\\', 2 * back).Append('"').ToString();
        }

        /// <summary>The full path of a program in PATH, or null. The current folder does not count.</summary>
        public static string OnPath(string exe)
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { string f = Path.Combine(d.Trim().Trim('"'), exe); if (Path.IsPathRooted(f) && File.Exists(f)) return f; } catch (ArgumentException) { }      // a bad folder name in PATH
            return null;
        }
    }
}
