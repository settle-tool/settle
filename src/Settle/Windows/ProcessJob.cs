using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.JobObjects;

namespace Settle.Windows;

/// <summary>
/// A job: processes, and every process they start, that end together when it is disposed. Windows also ends them if settle itself is
/// ended first.
/// </summary>
[SupportedOSPlatform("windows10.0.22000")]
internal sealed unsafe class ProcessJob : IDisposable
{
    readonly SafeFileHandle job;

    HANDLE Handle => (HANDLE)job.DangerousGetHandle();

    public ProcessJob()
    {
        job = PInvoke.CreateJobObject(null, null);
        if (job.IsInvalid)
            throw new Win32Exception();
        var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!PInvoke.SetInformationJobObject(Handle, JOBOBJECTINFOCLASS.JobObjectExtendedLimitInformation, &limits, (uint)sizeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)))
            throw new Win32Exception();
    }

    /// <exception cref="Win32Exception">Windows did not allow it.</exception>
    public void Add(HANDLE process)
    {
        if (!PInvoke.AssignProcessToJobObject(Handle, process))
            throw new Win32Exception();
    }

    /// <summary>Whether any of its processes still runs.</summary>
    public bool IsRunning
    {
        get
        {
            JOBOBJECT_BASIC_ACCOUNTING_INFORMATION counts;
            return PInvoke.QueryInformationJobObject(
                    Handle, JOBOBJECTINFOCLASS.JobObjectBasicAccountingInformation, &counts, (uint)sizeof(JOBOBJECT_BASIC_ACCOUNTING_INFORMATION), null)
                && counts.ActiveProcesses > 0;
        }
    }

    /// <summary>Ends the processes, and waits a moment until they are gone, because until then they hold their files.</summary>
    public void Dispose()
    {
        PInvoke.TerminateJobObject(Handle, 1);
        var waited = Stopwatch.StartNew();
        while (IsRunning && waited.Elapsed < TimeSpan.FromSeconds(5))
            Thread.Sleep(50);
        job.Dispose();
    }
}
