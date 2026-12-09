using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Diagnostics.Runtime;
using Microsoft.Diagnostics.Runtime.Utilities.DbgEng;
using WinSW.Native;
using Xunit;

namespace WinSW.Tests.Util
{
    internal sealed class InterProcessCodeCoverageSession : IDebugEventCallbacks
    {
        private const int AttachProcessSlot = 12;

        private readonly Type trackerType;
        private readonly FieldInfo hitsField;

        private readonly IDisposable dbgEng;
        private readonly IDebugControl control;
        private readonly DataTarget target;
        private readonly Thread thread;

        private List<Exception> exceptions;
        private bool exited;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int AttachProcessDelegate(nint client, ulong server, uint processId, DEBUG_ATTACH flags);

        [DefaultDllImportSearchPaths(DllImportSearchPath.LegacyBehavior)]
        [DllImport("dbgeng.dll")]
        private static extern int DebugCreate(in Guid interfaceId, out nint debugClient);

        internal static InterProcessCodeCoverageSession StartIfInstrumented(string serviceName)
        {
            var trackerType = typeof(Program).Assembly.GetTypes().SingleOrDefault(type => type.Namespace == "Coverlet.Core.Instrumentation.Tracker");
            return trackerType is null ? null : new InterProcessCodeCoverageSession(serviceName, trackerType);
        }

        private InterProcessCodeCoverageSession(string serviceName, Type trackerType)
        {
            this.trackerType = trackerType;
            var hitsField = this.hitsField = trackerType.GetField("HitsArray", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(hitsField);

            using var scm = ServiceManager.Open(ServiceApis.ServiceManagerAccess.Connect);
            using var sc = scm.OpenService(serviceName, ServiceApis.ServiceAccess.QueryStatus);

            int processId = sc.ProcessId;
            Assert.True(processId >= 0);

            var guid = new Guid("27fe5639-8407-4f47-8364-ee118fb08ac8");
            int hr = DebugCreate(in guid, out nint pointer);
            AssertEx.Succeeded(hr);
            try
            {
                var dbgEng = this.dbgEng = IDebugClient.Create(pointer);
                var client = (IDebugClient)dbgEng;
                this.control = (IDebugControl)dbgEng;

                // ClrMD 的 AttachProcess 尚未实现，直接调用 Windows SDK 的 IDebugClient 接口。
                nint vtable = Marshal.ReadIntPtr(pointer);
                nint method = Marshal.ReadIntPtr(vtable, AttachProcessSlot * IntPtr.Size);
                var attachProcess = Marshal.GetDelegateForFunctionPointer<AttachProcessDelegate>(method);
                hr = attachProcess(pointer, 0, (uint)processId, DEBUG_ATTACH.DEFAULT);
                AssertEx.Succeeded(hr);

                hr = client.SetEventCallbacks(this);
                AssertEx.Succeeded(hr);

                this.target = DataTarget.CreateFromDbgEng(pointer);
            }
            finally
            {
                _ = Marshal.Release(pointer);
            }

            this.thread = new Thread(() =>
            {
                try
                {
                    using (this.dbgEng)
                    using (this.target)
                    {
                        do
                        {
                            // ClrMD 将超时转成无符号毫秒数，DbgEng 用 uint.MaxValue 表示无限等待。
                            int hr = this.control.WaitForEvent(TimeSpan.FromMilliseconds(uint.MaxValue));
                            AssertEx.Succeeded(hr);
                        }
                        while (!this.exited);
                    }
                }
                catch (Exception e)
                {
                    (this.exceptions ??= new List<Exception>()).Add(e);
                }
            });
            this.thread.Start();
        }

        public DEBUG_EVENT EventInterestMask => DEBUG_EVENT.EXIT_PROCESS;

        /// <exception cref="AggregateException" />
        internal void Wait()
        {
            this.thread.Join();

            if (this.exceptions != null)
            {
                throw new AggregateException(this.exceptions);
            }
        }

        DEBUG_STATUS IDebugEventCallbacks.OnExitProcess(int exitCode)
        {
            this.exited = true;

            try
            {
                var clr = this.target.ClrVersions.Single();
                string runtimeDirectory = RuntimeEnvironment.GetRuntimeDirectory();
                string dacPath = Path.Combine(runtimeDirectory, "mscordaccore.dll");
                // 服务与测试宿主使用同一套运行时时，直接使用该安装目录中的 DAC。
                bool hasMatchingDac = string.Equals(clr.ModuleInfo.FileName, Path.Combine(runtimeDirectory, "coreclr.dll"), StringComparison.OrdinalIgnoreCase)
                    && File.Exists(dacPath);
                using var runtime = hasMatchingDac ? clr.CreateRuntime(dacPath) : clr.CreateRuntime();

                ClrModule module = runtime.EnumerateModules().First(module => module.Name == typeof(Program).Assembly.Location);

                var type = module.GetTypeByName(this.trackerType.FullName);
                var field = type.GetStaticFieldByName(this.hitsField.Name);
                var array = field.ReadObject(runtime.AppDomains.Single()).AsArray();

                int[] hits = (int[])this.hitsField.GetValue(null);

                int[] values = array.ReadValues<int>(0, hits.Length);
                for (int i = 0; i < hits.Length; i++)
                {
                    hits[i] += values[i];
                }
            }
            catch (Exception e)
            {
                (this.exceptions ??= new List<Exception>()).Add(e);
            }

            return DEBUG_STATUS.BREAK;
        }
    }
}
