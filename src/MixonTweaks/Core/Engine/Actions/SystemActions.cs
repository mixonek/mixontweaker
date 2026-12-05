using System.Text.Json.Nodes;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>Changes the startup type of a service (and stops it when it is disabled).</summary>
public sealed class ServiceStartAction : TweakAction
{
    public ServiceStartAction(string serviceName, ServiceStartMode target, ServiceStartMode windowsDefault)
    {
        ServiceName = serviceName;
        Target = target;
        WindowsDefault = windowsDefault;
    }

    public string ServiceName { get; }

    public ServiceStartMode Target { get; }

    public ServiceStartMode WindowsDefault { get; }

    public override string Signature => $"svc|{ServiceName}".ToLowerInvariant();

    public override string KindLabel => "Service";

    public override string Describe() =>
        $"Service {ServiceName}: startup type {ServiceText(Target)}{(Target == ServiceStartMode.Disabled ? " (stopped now)" : string.Empty)}";

    public override string DescribeRevert() => $"Restores the original startup type (Windows default: {ServiceText(WindowsDefault)}) and restarts the service if it was running.";

    public static string ServiceText(ServiceStartMode mode) => mode switch
    {
        ServiceStartMode.AutomaticDelayed => "Automatic (Delayed Start)",
        _ => mode.ToString(),
    };

    protected override IReadOnlyList<string>? StateKeys { get; } = new[] { "startMode" };

    public override Task<ActionState> DetectAsync(TweakContext context)
    {
        var services = context.Platform.Services;
        if (!services.Exists(ServiceName))
        {
            return Task.FromResult(ActionState.Unavailable($"Service {ServiceName} is not installed"));
        }

        return Task.FromResult(ActionState.From(services.GetStartMode(ServiceName) == Target));
    }

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var services = context.Platform.Services;
        var mode = services.GetStartMode(ServiceName);
        var running = services.IsRunning(ServiceName);
        var data = new JsonObject
        {
            ["startMode"] = mode?.ToString(),
            ["running"] = running,
        };
        return Task.FromResult(Snapshot($"Service {ServiceName}: {(mode is null ? "unknown" : ServiceText(mode.Value))}, {(running ? "running" : "stopped")}", data));
    }

    public override async Task ApplyAsync(TweakContext context)
    {
        var services = context.Platform.Services;
        services.SetStartMode(ServiceName, Target);
        if (Target == ServiceStartMode.Disabled && services.IsRunning(ServiceName))
        {
            try
            {
                await services.StopAsync(ServiceName, context.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                context.Log.Warn($"Service {ServiceName} is disabled but could not be stopped now ({ex.Message}). It will not start after the next restart.");
            }
        }
    }

    public override async Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var services = context.Platform.Services;
        var modeText = snapshot.Data["startMode"]?.GetValue<string>();
        var mode = modeText is not null && Enum.TryParse<ServiceStartMode>(modeText, out var parsed) ? parsed : WindowsDefault;
        services.SetStartMode(ServiceName, mode);
        if (snapshot.Data["running"]?.GetValue<bool>() == true && !services.IsRunning(ServiceName) && mode != ServiceStartMode.Disabled)
        {
            try
            {
                await services.StartAsync(ServiceName, context.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                context.Log.Warn($"Service {ServiceName} startup type was restored but it could not be started now ({ex.Message}).");
            }
        }
    }

    public override Task RevertToDefaultAsync(TweakContext context)
    {
        context.Platform.Services.SetStartMode(ServiceName, WindowsDefault);
        return Task.CompletedTask;
    }
}

/// <summary>Enables or disables a scheduled task.</summary>
public sealed class ScheduledTaskAction : TweakAction
{
    public ScheduledTaskAction(string taskPath, bool enable = false)
    {
        TaskPath = taskPath;
        Enable = enable;
    }

    public string TaskPath { get; }

    public bool Enable { get; }

    public override string Signature => $"task|{TaskPath}".ToLowerInvariant();

    public override string KindLabel => "Task";

    public override string Describe() => $"Scheduled task {TaskPath}: {(Enable ? "enabled" : "disabled")}";

    public override string DescribeRevert() => "Restores the original enabled/disabled state of the task.";

    public override Task<ActionState> DetectAsync(TweakContext context)
    {
        var state = context.Platform.Tasks.GetState(TaskPath);
        if (state is null)
        {
            return Task.FromResult(ActionState.Unavailable($"Task {TaskPath} does not exist"));
        }

        return Task.FromResult(ActionState.From(state == (Enable ? ScheduledTaskState.Enabled : ScheduledTaskState.Disabled)));
    }

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var state = context.Platform.Tasks.GetState(TaskPath);
        var data = new JsonObject { ["state"] = state?.ToString() };
        return Task.FromResult(Snapshot($"Task {TaskPath}: {state?.ToString() ?? "missing"}", data));
    }

    public override Task ApplyAsync(TweakContext context)
    {
        context.Platform.Tasks.SetEnabled(TaskPath, Enable);
        return Task.CompletedTask;
    }

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var text = snapshot.Data["state"]?.GetValue<string>();
        if (text is not null && Enum.TryParse<ScheduledTaskState>(text, out var state) && context.Platform.Tasks.GetState(TaskPath) is not null)
        {
            context.Platform.Tasks.SetEnabled(TaskPath, state == ScheduledTaskState.Enabled);
        }

        return Task.CompletedTask;
    }

    public override Task RevertToDefaultAsync(TweakContext context)
    {
        if (context.Platform.Tasks.GetState(TaskPath) is not null)
        {
            context.Platform.Tasks.SetEnabled(TaskPath, !Enable);
        }

        return Task.CompletedTask;
    }
}
