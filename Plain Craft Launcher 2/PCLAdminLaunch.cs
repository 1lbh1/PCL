using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// PCL（改版）联机模块提权启动壳
// 参数：<stopFile> <targetExe> <argsFile> <logFile>
// 作用：以管理员权限启动目标进程，把它的输出转发到 logFile，收到 stopFile 后结束目标进程并退出。
// 关键点：把目标进程放进 Job 对象（KILL_ON_JOB_CLOSE），这样无论本进程是正常退出还是被强杀，
//        联机模块都会随之结束，不会在后台残留。
static class Program
{
    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr hObject);

    const int JobObjectExtendedLimitInformation = 9;
    const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

    static IntPtr CreateKillOnCloseJob()
    {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        int len = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
        IntPtr ptr = Marshal.AllocHGlobal(len);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ptr, (uint)len))
            {
                CloseHandle(job);
                return IntPtr.Zero;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        return job;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 4) return 2;
        string stopFile = args[0];
        string target = args[1];
        string argsFile = args[2];
        string logFile = args[3];

        string childArgs = "";
        try { if (File.Exists(argsFile)) childArgs = File.ReadAllText(argsFile, Encoding.UTF8); } catch { }

        Process p = null;
        StreamWriter log = null;
        IntPtr job = IntPtr.Zero;
        try
        {
            log = new StreamWriter(logFile, false, new UTF8Encoding(false));
            log.AutoFlush = true;

            p = new Process();
            p.StartInfo = new ProcessStartInfo(target, childArgs)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(target)
            };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) { try { log.WriteLine(e.Data); } catch { } } };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) { try { log.WriteLine(e.Data); } catch { } } };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            // 放进 Job：本进程一消失，联机模块就会被系统一起清掉
            try
            {
                job = CreateKillOnCloseJob();
                if (job != IntPtr.Zero)
                {
                    if (!AssignProcessToJobObject(job, p.Handle))
                    {
                        try { log.WriteLine("__WARN__ 无法把联机模块加入 Job 对象，退出时可能残留"); } catch { }
                    }
                }
            }
            catch { }

            while (!p.HasExited)
            {
                if (File.Exists(stopFile))
                {
                    try { p.Kill(); } catch { }
                    break;
                }
                Thread.Sleep(150);
            }
            try { p.WaitForExit(3000); } catch { }

            int code = 0;
            try { code = p.ExitCode; } catch { }
            try { log.WriteLine("__EXIT__ " + code); } catch { }
            return code;
        }
        catch (Exception ex)
        {
            try { if (log != null) log.WriteLine("__ERROR__ " + ex.Message); } catch { }
            return 1;
        }
        finally
        {
            // 先确保联机模块确实没了，再关 Job
            try { if (p != null && !p.HasExited) p.Kill(); } catch { }
            try { if (log != null) log.Dispose(); } catch { }
            try { if (p != null) p.Dispose(); } catch { }
            if (job != IntPtr.Zero) { try { CloseHandle(job); } catch { } }
            try { if (File.Exists(stopFile)) File.Delete(stopFile); } catch { }
            try { if (File.Exists(argsFile)) File.Delete(argsFile); } catch { }
        }
    }
}
