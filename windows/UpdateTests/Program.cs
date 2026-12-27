// Every public static method of a class named ...Tests is a test: it calls Check.Is. "dotnet run Name" runs only the ones with Name in them.
using System.Reflection;

var only = args.FirstOrDefault();
foreach (var t in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.Name.EndsWith("Tests")).OrderBy(t => t.Name))
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        if (only == null || (t.Name + "." + m.Name).Contains(only, StringComparison.OrdinalIgnoreCase))
            try { if (m.Invoke(null, null) is Task k) await k; } catch (Exception e) { Check.Is(m.Name + " ran: " + (e.InnerException ?? e).Message, false); }
Console.WriteLine(Check.Failed == 0 ? "all passed" : Check.Failed + " failed");
return Check.Failed == 0 ? 0 : 1;

static class Check
{
    public static int Failed;
    public static void Is(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) Failed++; }
}
