using System;
using System.Diagnostics;
using SoulComputerUse.Windows.Hosting.Startup.Split;
using System.Security.Principal;
using SoulComputerUse.Windows.Hosting.Startup.Phases;
using SoulComputerUse.Windows.Native;
using SoulComputerUse.Windows.Rdp.Launch;

namespace SoulComputerUse.Windows.ChildSessions;

/// <summary>Starts the agent in the newly logged-on session without relying on Explorer startup items.</summary>
public static class ChildSessionAgentBootstrap
{
    private const int TaskCreate = 2;
    private const int InteractiveToken = 3;
    private const int ExecuteAction = 0;
    private const int UseSessionId = 4;

    internal static void ValidateTarget(int sessionId, int consoleId, int hostId)
    {
        if (sessionId <= 0 || sessionId == consoleId || sessionId == hostId)
        {
            throw new InvalidOperationException("The agent requires a distinct logged-on child session.");
        }
    }

    private static bool ShellStarted(int sessionId)
    {
        bool found = false;
        foreach (Process shell in Process.GetProcessesByName("explorer"))
        {
            using (shell)
            {
                found |= shell.SessionId == sessionId;
            }
        }

        return found;
    }

    /// <summary>Keep the triggerless task only until the authenticated pipe attaches or startup fails.</summary>
    public static AfterLogonResult LaunchAndAttach(
        AgentLaunchRequest request,
        int sessionId,
        IWaitClock clock,
        Func<bool> cancelled,
        Func<AfterLogonResult> attach)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(attach);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(cancelled);
        ValidateTarget(sessionId, WtsSessionProbe.GetActiveConsoleSessionId(), WtsSessionProbe.GetCurrentProcessSessionId());
        // WTS can report the account before its interactive desktop can accept tasks.
        Stopwatch elapsed = Stopwatch.StartNew();
        while (!ShellStarted(sessionId))
        {
            if (cancelled())
            {
                throw new OperationCanceledException("The session window was closed.");
            }

            if (elapsed.Elapsed >= TimeSpan.FromSeconds(30))
            {
                throw new TimeoutException("The child desktop shell did not start within 30 seconds.");
            }

            clock.Wait(TimeSpan.FromMilliseconds(200));
        }

        string arguments = AgentLaunchCommandLine.BuildArguments(
            request.SessionId, request.Nonce, request.AuthTier, request.GateStrength);
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string account = identity.Name;
        string name = $"SoulComputerUse-{Guid.NewGuid():N}";
        Type scheduler = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
        dynamic taskScheduler = Activator.CreateInstance(scheduler)!;
        taskScheduler.Connect();
        dynamic folder = taskScheduler.GetFolder(@"\");
        dynamic definition = taskScheduler.NewTask(0);
        definition.Principal.UserId = account;
        definition.Principal.LogonType = InteractiveToken;
        definition.Principal.RunLevel = 0;
        definition.Settings.DisallowStartIfOnBatteries = false;
        definition.Settings.StopIfGoingOnBatteries = false;
        definition.Settings.ExecutionTimeLimit = "PT0S";
        dynamic action = definition.Actions.Create(ExecuteAction);
        action.Path = request.ExecutablePath;
        // Never persist the binding nonce in the registered definition.
        action.Arguments = "$(Arg0)";
        dynamic task = folder.RegisterTaskDefinition(name, definition, TaskCreate, account, null, InteractiveToken);
        try
        {
            task.RunEx(arguments, UseSessionId, sessionId, account);
            return attach();
        }
        finally
        {
            folder.DeleteTask(name, 0);
        }
    }
}
