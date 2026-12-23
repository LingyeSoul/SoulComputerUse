using System;
using SoulComputerUse.Windows.ChildSessions;
using SoulComputerUse.Windows.Rdp.Launch;

namespace SoulComputerUse.ContractTests;

[TestClass]
public sealed class ChildSessionAgentBootstrapTests
{
    [TestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void RejectsMissingConsoleAndHostSessions(int target)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => ChildSessionAgentBootstrap.ValidateTarget(target, 1, 2));
    }

    [TestMethod]
    public void ChildLaunchUsesTheSameBindingAsTheAlternateShell()
    {
        ChildSessionAgentBootstrap.ValidateTarget(3, 1, 2);
        const string path = @"C:\Program Files\SoulComputerUse\SoulComputerUse.SessionAgent.exe";
        string session = Guid.NewGuid().ToString("D");
        string nonce = Guid.NewGuid().ToString("N");
        string arguments = AgentLaunchCommandLine.BuildArguments(session, nonce, null, null);
        Assert.AreEqual(AgentLaunchCommandLine.Build(path, session, nonce, null, null), $"\"{path}\" {arguments}");
    }
}
