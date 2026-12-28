using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using TaskBoard;

internal static class Pages
{
    internal static string At(string path, [CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "..", "..", path);

    // The first case in which docs/dev/rules.js and the mod disagree, or nothing. Null without Node.js.
    internal static string Different()
    {
        Process node;
        try { node = Process.Start(new ProcessStartInfo("node", $"\"{At("tests/simulator.js")}\"") { RedirectStandardOutput = true }); }
        catch (System.ComponentModel.Win32Exception) { return null; }
        int cases = 0;
        while (node.StandardOutput.ReadLine() is { } line)
        {
            string[] parts = line.Split(' ');
            int i = 0;
            bool Is() => parts[i++] == "true";
            float Number() => float.Parse(parts[i++], CultureInfo.InvariantCulture);
            T One<T>() where T : struct => Enum.Parse<T>(parts[i++]);
            // In the order of simulator.js.
            var facts = new FlightFacts
            {
                Human = Is(), OnGround = Is(), Target = One<TargetKind>(), TargetDistance = Number(), WeaponRange = Number(), CargoLoaded = Is(),
                Drones = One<FlightTask>(), RadarFitted = Is(), RadarOn = Is(), Lasing = Is(), Armed = Is(), AnyAmmo = Is(), OrdnanceSpent = Is(),
                AirRole = Number(), SurfaceRole = Number(), RadarRole = Number(), SurfaceSpent = Is(), AirSpent = Is(), Landing = Is(), HeadingHome = Is(),
                LastTarget = One<TargetKind>(), LastTargetDistance = Number(), HasObjective = Is(), ObjectiveDistance = Number(), Rescue = Is(), RescueDistance = Number()
            };
            FlightIntent intent = FlightRules.Resolve(facts);
            cases++;
            if ($"{intent.Task} {intent.Phase}" == $"{parts[i]} {parts[i + 1]}") continue;
            node.Kill();
            return $"{line}, but {intent.Task} {intent.Phase} in the mod";
        }
        node.WaitForExit();
        return node.ExitCode == 0 && cases > 0 ? "" : "simulator.js failed";
    }
}
