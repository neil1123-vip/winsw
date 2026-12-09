using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.ServiceProcess;
using System.Xml;
using WinSW.Tests.Util;
using Xunit;
using Helper = WinSW.Tests.Util.CommandLineTestHelper;

namespace WinSW.Tests
{
    public class CommandLineTests
    {
        [ElevatedFact]
        public void Install_Start_Stop_Uninstall_Console_App()
        {
            using var config = Helper.TestXmlServiceConfig.FromXml(Helper.SeedXml);

            try
            {
                _ = Helper.Test(new[] { "install", config.FullPath }, config);

                using var controller = new ServiceController(config.Name);
                Assert.Equal(config.DisplayName, controller.DisplayName);
                Assert.False(controller.CanStop);
                Assert.False(controller.CanShutdown);
                Assert.False(controller.CanPauseAndContinue);
                Assert.Equal(ServiceControllerStatus.Stopped, controller.Status);
                Assert.Equal(ServiceType.Win32OwnProcess, controller.ServiceType);

#if NET
                InterProcessCodeCoverageSession session = null;
                try
                {
                    try
                    {
                        _ = Helper.Test(new[] { "start", config.FullPath }, config);
                        controller.Refresh();
                        Assert.Equal(ServiceControllerStatus.Running, controller.Status);
                        Assert.True(controller.CanStop);

                        Assert.EndsWith(
                            ServiceMessages.StartedSuccessfully + Environment.NewLine,
                            File.ReadAllText(Path.ChangeExtension(config.FullPath, ".wrapper.log")));

                        if (Environment.GetEnvironmentVariable("System.DefinitionId") != null)
                        {
                            session = InterProcessCodeCoverageSession.StartIfInstrumented(config.Name);
                        }
                    }
                    finally
                    {
                        _ = Helper.Test(new[] { "stop", config.FullPath }, config);
                        controller.Refresh();
                        Assert.Equal(ServiceControllerStatus.Stopped, controller.Status);

                        Assert.EndsWith(
                            ServiceMessages.StoppedSuccessfully + Environment.NewLine,
                            File.ReadAllText(Path.ChangeExtension(config.FullPath, ".wrapper.log")));
                    }
                }
                finally
                {
                    session?.Wait();
                }
#endif
            }
            finally
            {
                _ = Helper.Test(new[] { "uninstall", config.FullPath }, config);
            }
        }

        [Fact]
        public void FailOnUnknownCommand()
        {
            const string commandName = "unknown";
            var previousCulture = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                var result = Helper.ErrorTest(new[] { commandName });

                Assert.Equal($"Unrecognized command or argument '{commandName}'.\r\n\r\n", result.Error);
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }
        }

        [Fact]
        public void RestartSelfAttemptsToLaunchChildProcess()
        {
            var document = new XmlDocument();
            document.LoadXml("<service><autoRefresh>false</autoRefresh></service>");
            var config = new MissingExecutableConfig(document);

            var result = Helper.ErrorTest(new[] { "restart!" }, config);

            Assert.StartsWith("Failed to invoke restart.", Assert.IsType<CommandException>(result.Exception).Message);
        }

        /// <summary>
        /// https://github.com/kohsuke/winsw/issues/206
        /// </summary>
        [Fact(Skip = "unknown")]
        public void ShouldNotPrintLogsForStatusCommand()
        {
            string cliOut = Helper.Test(new[] { "status" });
            Assert.Equal("NonExistent" + Environment.NewLine, cliOut);
        }

        [Fact]
        public void Customize()
        {
            const string OldCompanyName = "CloudBees, Inc.";
            const string NewCompanyName = "CLOUDBEES, INC.";

            string inputPath = Layout.WinSWExe;

            Assert.Equal(OldCompanyName, FileVersionInfo.GetVersionInfo(inputPath).CompanyName);

            // deny write access
            using var file = File.OpenRead(inputPath);

            string outputPath = Path.GetTempFileName();
            Program.TestExecutablePath = inputPath;
            try
            {
                _ = Helper.Test(new[] { "customize", "-o", outputPath, "--manufacturer", NewCompanyName });

                Assert.Equal(NewCompanyName, FileVersionInfo.GetVersionInfo(outputPath).CompanyName);
            }
            finally
            {
                Program.TestExecutablePath = null;
                File.Delete(outputPath);
            }
        }

        [Fact]
        public void CustomizePreservesAppendedDataAcrossRepeatedUpdates()
        {
            string directory = FilesystemTestHelper.CreateTmpDirectory();
            string inputPath = Path.Combine(directory, "input.exe");
            string firstOutputPath = Path.Combine(directory, "first.exe");
            string secondOutputPath = Path.Combine(directory, "second.exe");
            byte[] payload = "single-file payload"u8.ToArray();

            try
            {
                File.Copy(Layout.WinSWExe, inputPath);
                // 模拟单文件发布时追加在 PE 节之后的数据，避免在测试中重新发布。
                using (var file = File.Open(inputPath, FileMode.Append))
                {
                    file.Write(payload);
                }

                new FileInfo(inputPath).IsReadOnly = true;
                foreach (var (source, output, companyName) in new[]
                {
                    (inputPath, firstOutputPath, "示例公司 WinSW 1"),
                    (firstOutputPath, secondOutputPath, "CLOUDBEES, INC."),
                })
                {
                    Program.TestExecutablePath = source;
                    _ = Helper.Test(new[] { "customize", "-o", output, "--manufacturer", companyName });

                    Assert.Equal(companyName, FileVersionInfo.GetVersionInfo(output).CompanyName);
                    byte[] customized = File.ReadAllBytes(output);
                    Assert.Equal(new FileInfo(source).Length, customized.LongLength);
                    Assert.Equal(payload, customized[^payload.Length..]);
                    Assert.True(new FileInfo(output).IsReadOnly);
                }

                Assert.True(new FileInfo(inputPath).IsReadOnly);
            }
            finally
            {
                Program.TestExecutablePath = null;
                foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
                {
                    file.IsReadOnly = false;
                }

                Directory.Delete(directory, true);
            }
        }

        private sealed class MissingExecutableConfig : XmlServiceConfig
        {
            public MissingExecutableConfig(XmlDocument document)
                : base(document)
            {
            }

            public override string ExecutablePath { get; } = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.exe");
        }
    }
}
