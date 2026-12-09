using Xunit;

namespace WinSW.Tests.Util
{
    // 配置测试会临时设置进程级 BASE，依赖该变量的用例需在同一集合内串行执行。
    [CollectionDefinition]
    public sealed class ProcessEnvironmentCollection
    {
    }
}
