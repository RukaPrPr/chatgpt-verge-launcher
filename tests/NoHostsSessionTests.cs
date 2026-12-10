using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using ChatGptVergeLauncher;

internal static class NoHostsSessionTests
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    private static void ExpectIO(Action action, string label)
    {
        try { action(); }
        catch (IOException) { Check(true, label); return; }
        throw new Exception(label);
    }

    private static void CheckComRepair(string exe)
    {
        var expected = NetworkGuard.RuleFor(exe);
        dynamic rule = WindowsGuardPolicy.DetachedRule(expected);
        try {
            rule.Enabled = false; rule.Action = 1; rule.Direction = 1; rule.Protocol = 6; rule.LocalPorts = "12345";
            rule.RemoteAddresses = "192.0.2.1"; rule.LocalAddresses = "192.0.2.2"; rule.Profiles = 1;
            rule.InterfaceTypes = "Wireless";
            WindowsGuardPolicy.RestoreSettings(rule, expected);
            Check((bool)rule.Enabled && (int)rule.Action == 0 && (int)rule.Direction == 2 && (int)rule.Protocol == 256 && (int)rule.Profiles == 7 &&
                (string)rule.RemoteAddresses == expected.RemoteAddresses && (string)rule.LocalAddresses == "*" &&
                (string)rule.InterfaceTypes == "All", "disabled and narrowed Windows COM rule restored in place on a detached fixture");
        } finally { Marshal.ReleaseComObject(rule); }
    }

    private static int StartFixtureApp(string mutex, string marker)
    {
        var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
            "--child " + mutex + " " + PackageLaunch.QuoteArgument(marker));
        info.UseShellExecute = false; info.CreateNoWindow = true;
        using (var app = Process.Start(info)) return app.Id;
    }

    private static void Sessions(string fixture, string exe)
    {
        string mutex = @"Global\CodexVergeTest-" + Guid.NewGuid().ToString("N");
        string marker = Path.Combine(fixture, "fixture-app.txt");
        string packageRoot = Path.GetDirectoryName(exe);
        string fullName = Path.GetFileName(Path.GetDirectoryName(packageRoot));
        var installed = GuardPlan.ForInstalledPackage(fullName);
        Check(installed.Programs.SequenceEqual(GuardPlan.Create(exe).Programs), "repair independently resolves the same installed Codex package and dedicated programs");
        var plan = new GuardPlan { PackageRoot = packageRoot, Programs = new[] { exe } };
        string second = installed.Programs.First(path => path != exe);
        var policy = new FakePolicy();
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int launches = 0, prompts = 0;
        using (var guard = new NetworkGuard(policy, paths => paths.Any(running.Contains), message => { }))
        {
            Func<RelaySession.LaunchPlan> prepare = delegate {
                return new RelaySession.LaunchPlan(7896, delegate {
                    if (!guard.IsReady(plan)) throw new Exception("attempt to start an unprotected app");
                    launches++;
                    return StartFixtureApp(mutex, marker);
                }, plan);
            };
            Action<GuardPlan> repair = requested => {
                prompts++;
                RelaySession.WithSessionLock(mutex, delegate { guard.Repair(requested); });
            };
            Action start = () => RelaySession.RunPersistent(prepare, guard, repair, mutex);
            RelaySession.RunPersistent(delegate { return null; }, guard, repair, mutex);
            Check(prompts == 0 && launches == 0, "preflight stop does not request elevation");
            start();
            Check(launches == 1 && prompts == 1 && policy.Writes == 2 && policy.Rules.Count == 2,
                "first launch requests one repair and retains both rules after exit");
            start();
            Check(launches == 2 && prompts == 1 && policy.Writes == 2, "second launch uses zero elevated calls and zero firewall writes");
            var outbound = policy.Rules.Single(rule => rule.Direction == 2);
            policy.Rules.RemoveAll(rule => rule.Direction == 1);
            start();
            Check(prompts == 2 && policy.Writes == 3 && policy.Rules.Contains(outbound), "missing inbound rule restored without rewriting healthy outbound rule");
            var inbound = policy.Rules.Single(rule => rule.Direction == 1);
            outbound.Enabled = false; outbound.Direction = 1; outbound.Profiles = 2; outbound.HasScopeRestrictions = true;
            running.Add(exe);
            start();
            Check(prompts == 3 && policy.Writes == 4 && policy.Rules.Contains(inbound), "damaged outbound rule repaired in place even for a live component");
            running.Clear();
            policy.Rules.Single(rule => rule.Direction == 1).HasScopeRestrictions = true;
            Check(!guard.IsReady(plan), "narrowed interface or local address scope requires repair");
            guard.Repair(plan);

            var oldPlan = plan;
            plan = new GuardPlan { PackageRoot = packageRoot, Programs = new[] { second } };
            int before = launches;
            policy.FailAfter = 1;
            ExpectIO(start, "partial installation fails closed during path migration");
            Check(launches == before && policy.Rules.Count(rule => rule.Program == exe) == 2 &&
                policy.Rules.Count(rule => rule.Program == second) == 1, "prior version stays protected until new paths verify");
            policy.FailAfter = -1;
            running.Add(exe);
            start();
            Check(guard.IsReady(plan) && policy.Rules.Count == 4, "successful retry fills missing direction and preserves live old paths");
            int writes = policy.Writes, elevations = prompts;
            start();
            Check(policy.Writes == writes && prompts == elevations, "live obsolete paths do not trigger repeated elevation");
            running.Clear();
            start();
            Check(policy.Rules.Count == 2 && policy.Rules.All(rule => rule.Program == second), "stopped obsolete paths retired while new paths stay protected");

            before = launches;
            var good = policy.Rules[0];
            var duplicate = NetworkGuard.RuleFor(second, good.Direction);
            duplicate.Group = "another rule group";
            policy.Rules.Add(duplicate);
            writes = policy.Writes; elevations = prompts;
            ExpectIO(start, "ambiguous same-name foreign rule blocks launch");
            policy.Rules.Remove(good);
            ExpectIO(start, "foreign rule alone cannot substitute for an owned rule");
            Check(policy.Rules.Contains(duplicate) && policy.Writes == writes && prompts == elevations, "foreign and colliding rules left intact without elevation");
            policy.Rules.Remove(duplicate);
            policy.Available = false;
            ExpectIO(start, "unavailable firewall blocks launch without invoking a repair");
            policy.Available = true;
            ExpectIO(() => RelaySession.RunPersistent(prepare, guard, requested => { throw new IOException("UAC cancelled"); }, mutex),
                "cancelled repair cannot launch Codex");
            ExpectIO(() => RelaySession.RunPersistent(prepare, guard, requested => { }, mutex),
                "parent independently rechecks after an unsuccessful repair");
            Check(launches == before && policy.Writes == writes, "failed checks or declined repair never fall back to a direct launch");
            ExpectIO(() => RelaySession.RunPersistent(prepare, guard, requested => {
                guard.Repair(requested); plan = oldPlan;
            }, mutex), "a package change during elevation forces a fresh preflight and blocks launch");
            Check(launches == before && File.ReadAllLines(marker).Length == launches, "ordinary launcher waits for each app and coordinates other launcher versions until exit");
        }
        using (var live = NetworkGuard.Open()) {
            if (!live.IsReady(installed)) { Console.WriteLine("SKIP installed rules do not yet cover this system; no repair requested"); return; }
            string liveMarker = Path.Combine(fixture, "read-only-fixture-app.txt");
            RelaySession.RunPersistent(() => new RelaySession.LaunchPlan(7896, () => StartFixtureApp(mutex, liveMarker), installed),
                live, requested => { throw new Exception("unexpected elevation request on live read-only test"); }, mutex);
            Check(File.Exists(liveMarker), "real installed firewall rules start a fixture via the production check with no elevation or writes");
        }
    }

    private static int Main(string[] args)
    {
        try {
            if (args.Length == 3 && args[0] == "--child") {
                using (var mutex = Mutex.OpenExisting(args[1])) {
                    if (mutex.WaitOne(0)) { mutex.ReleaseMutex(); return 2; }
                    File.AppendAllText(args[2], "session locked\r\n");
                }
                return 0;
            }
            string fixture = Path.GetFullPath(args[0]), exe = Path.GetFullPath(args[1]);
            Check(!RelaySession.UsesHosts && RelaySession.HelperArgument == "--repair-guard", "persistent no-hosts build selected");
            CheckComRepair(exe);
            string hosts = Path.Combine(fixture, "hosts");
            string tracked = Path.Combine(fixture, "owned-relay.txt");
            File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
            var tx = new HostsTransaction(hosts);
            typeof(HostsMapping).GetField("SystemPath", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, hosts);
            using (var held = new FileStream(hosts, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                RelaySession.RequireLegacyShutdown(tracked, tx);
                Sessions(fixture, exe);
                File.WriteAllText(tracked, "legacy owner");
                ExpectIO(() => RelaySession.RequireLegacyShutdown(tracked, tx), "old relay ownership is respected");
                Check(File.ReadAllText(tracked) == "legacy owner", "old ownership record is preserved");
                File.Delete(tracked);
                Directory.CreateDirectory(tx.RecoveryDirectory);
                File.WriteAllText(Path.Combine(tx.RecoveryDirectory, "pending.txn"), "fixture");
                ExpectIO(() => RelaySession.RequireLegacyShutdown(tracked, tx), "pending legacy hosts transaction is preserved");
            }
            Check(File.ReadAllText(hosts) == "127.0.0.1 localhost\r\n", "exclusively locked hosts preserved through all launches and repairs");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
