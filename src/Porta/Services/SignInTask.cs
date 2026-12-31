using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Xml.Linq;

namespace Porta.Services;

/// <summary>
/// "Start as early as possible": a Task Scheduler task that starts Porta the moment this user signs in, ahead of the
/// Run entries, which Windows starts one after another. For this user only, so it needs no administrator rights. The
/// Run entry stays as a backup; whichever start comes second just exits.
///
/// Only the installed copy creates, changes or removes it. Each start writes it again, so it points at the current
/// version and stays valid for another <see cref="ValidFor"/>. When Porta's folder is deleted without
/// <see cref="CleanupSwitch"/>, nothing renews the task and Windows removes it once that time is over.
/// </summary>
public static class SignInTask
{
    /// <summary>On the task's command line beside --startup, so Porta knows the task started it.</summary>
    public const string EarlySwitch = "--early";

    /// <summary>For an uninstaller, after --quit: removes the task, the Run entry, the search link and the Explorer entries, and exits.</summary>
    public const string CleanupSwitch = "--uninstall-cleanup";

    public static readonly TimeSpan ValidFor = TimeSpan.FromDays(30);

    private const int CreateOrUpdate = 6, InteractiveToken = 3;
    private static readonly object Gate = new();

    /// <summary>"Start Porta when I sign in" and Windows' own Startup switch both rule the task.</summary>
    public static bool Wanted(bool? startAtSignIn, bool early, bool offInWindows) => startAtSignIn == true && early && !offInWindows;

    /// <summary>The task's name holds the user's id: each user of a shared PC has their own.</summary>
    public static string NameFor(string userSid) => "Porta sign-in start " + userSid;

    /// <summary>
    /// Creates, renews or removes the task to match the settings as they are when it runs. Returns null when that
    /// worked, otherwise a sentence for the settings panel. Slow (it talks to a Windows service): not for the UI thread.
    /// </summary>
    /// <param name="askedByUser">The user just moved a switch. Otherwise a task they disabled in Task Scheduler stays disabled.</param>
    public static string? Sync(Func<bool> wanted, bool askedByUser)
    {
        if (!StartupRegistration.IsInstalledCopy)
            return askedByUser ? "This is a test copy. Only the installed Porta changes what starts at sign-in." : null;
        lock (Gate)
        {
            try
            {
                using var user = WindowsIdentity.GetCurrent();
                var sid = user.User!.Value;
                if (wanted()) Write(NameFor(sid), Xml(Environment.ProcessPath!, sid, DateTime.UtcNow + ValidFor), askedByUser);
                else Remove(NameFor(sid));
                return null;
            }
#pragma warning disable CA1031 // whatever Windows refuses, the Run entry still starts Porta
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Write("couldn't change the sign-in task: " + ex.Message);
                return "Windows didn't allow the change. Porta still starts at sign-in, after your other apps.";
            }
        }
    }

    /// <summary>Everything Porta added to Windows, gone, the slowest last. The exit code for <see cref="CleanupSwitch"/>.</summary>
    public static int Cleanup()
    {
        if (!StartupRegistration.IsInstalledCopy) return 1;
        bool links = WindowsLinks.Remove();
        StartupRegistration.Apply(false);
        return Sync(() => false, askedByUser: true) is null && links ? 0 : 1;
    }

    public static string Xml(string exe, string userSid, DateTime validUntilUtc)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        return new XElement(ns + "Task", new XAttribute("version", "1.2"),
            new XElement(ns + "RegistrationInfo",
                new XElement(ns + "Description", "Starts Porta as soon as you sign in. Switch it off in Porta: \"Start as early as possible\".")),
            new XElement(ns + "Triggers",
                new XElement(ns + "LogonTrigger", // no Delay: at once
                    new XElement(ns + "Enabled", true),
                    new XElement(ns + "EndBoundary", validUntilUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                    new XElement(ns + "UserId", userSid))),
            new XElement(ns + "Principals",
                new XElement(ns + "Principal", new XAttribute("id", "Author"),
                    new XElement(ns + "UserId", userSid),
                    new XElement(ns + "LogonType", "InteractiveToken"),
                    new XElement(ns + "RunLevel", "LeastPrivilege"))),
            new XElement(ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", false),
                new XElement(ns + "StopIfGoingOnBatteries", false),
                new XElement(ns + "ExecutionTimeLimit", "PT0S"), // no limit; the default ends Porta after 3 days
                new XElement(ns + "DeleteExpiredTaskAfter", "PT0S"),
                new XElement(ns + "Priority", 5)), // normal; the default, 7, is below normal
            new XElement(ns + "Actions", new XAttribute("Context", "Author"),
                new XElement(ns + "Exec",
                    new XElement(ns + "Command", exe),
                    new XElement(ns + "Arguments", $"{StartupRegistration.StartupSwitch} {EarlySwitch}"),
                    new XElement(ns + "WorkingDirectory", Path.GetDirectoryName(exe)))))
            .ToString();
    }

    // ---------- Task Scheduler (public only for the live test, which uses its own task name) ----------

    public static void Write(string name, string xml, bool enable)
    {
        dynamic folder = RootFolder();
        if (!enable && Find(folder, name) is { } existing && !(bool)existing.Enabled)
        {
            Log.Write("sign-in task left alone: it is disabled in Task Scheduler");
            return;
        }
        folder.RegisterTask(name, xml, CreateOrUpdate, null, null, InteractiveToken, null);
    }

    public static void Remove(string name)
    {
        dynamic folder = RootFolder();
        if (Find(folder, name) is not null) folder.DeleteTask(name, 0);
    }

    /// <summary>The task as Windows has it, or null.</summary>
    public static string? Read(string name) => Find(RootFolder(), name) is { } task ? (string)task.Xml : null;

    private static dynamic RootFolder()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        return service.GetFolder("\\");
    }

    private static dynamic? Find(dynamic folder, string name)
    {
        const int notFound = unchecked((int)0x80070002);
        try { return folder.GetTask(name); }
        catch (Exception ex) when (ex is FileNotFoundException || (ex is COMException && ex.HResult == notFound)) { return null; }
    }
}
