using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace ClassroomControl.App;

// Tek exe, üç görev. Exe'nin ADINA (ve birkaç komut satırı bayrağına) göre karar verir:
//   KursuOgrenci.exe              -> öğrenci uygulaması (Agent; --test, --watchdog aynen çalışır)
//   KursuOgretmen.exe             -> öğretmen konsolu (Server)
//   <herhangi>.exe --uninstall    -> "Uygulamalar"dan kaldırma ekranı
//   <herhangi>.exe --do-install / --do-uninstall <rol>  -> yönetici olarak sessiz iş (iç kullanım)
//   başka her ad (KursuKurulum.exe) -> kurulum ekranı
// Geliştirirken: KursuKurulum.exe --role ogrenci|ogretmen ile rol doğrudan açılabilir.
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 1) Yönetici olarak yapılan sessiz kurulum/kaldırma işleri
        if (args.Length >= 2 && args[0] == "--do-install")
        {
            var ci = Array.IndexOf(args, "--code-file");
            var codeFile = ci >= 0 && ci + 1 < args.Length ? args[ci + 1] : null;
            var pi = Array.IndexOf(args, "--password-file");
            var passwordFile = pi >= 0 && pi + 1 < args.Length ? args[pi + 1] : null;
            return Setup.Install(Role.FromId(args[1]) ?? throw new ArgumentException(args[1]), update: args.Contains("--update"), codeFile: codeFile, passwordFile: passwordFile);
        }
        if (args.Length >= 2 && args[0] == "--do-update")
            return Setup.ApplyUpdate(Role.FromId(args[1]) ?? throw new ArgumentException(args[1]));
        if (args.Length >= 2 && args[0] == "--do-uninstall")
        {
            var keep = args.Length >= 4 && args[2] == "--keep" && int.TryParse(args[3], out var k) ? k : 0;
            var pi = Array.IndexOf(args, "--password-file");
            var passwordFile = pi >= 0 && pi + 1 < args.Length ? args[pi + 1] : null;
            return Setup.Uninstall(Role.FromId(args[1]) ?? throw new ArgumentException(args[1]), keep, passwordFile);
        }

        var self = Role.FromExeName(Path.GetFileName(Environment.ProcessPath));

        // 2) Kaldırma ekranı ("Uygulamalar ve özellikler" bunu çağırır)
        if (args.Contains("--uninstall") && self is not null)
            return RunSetupUi(self, uninstall: true);

        // 3) Kurulmuş uygulama olarak çalış
        var role = self;
        var roleIdx = Array.IndexOf(args, "--role");
        if (roleIdx >= 0 && roleIdx + 1 < args.Length) role = Role.FromId(args[roleIdx + 1]);
        if (role is not null)
        {
            var rest = roleIdx >= 0 ? args.Where((_, i) => i != roleIdx && i != roleIdx + 1).ToArray() : args;
            RunEntryPoint(role == Role.Student ? typeof(Agent.TrayApp).Assembly : typeof(Server.MainForm).Assembly, rest);
            return 0;
        }

        // 4) Kurulum ekranı
        return RunSetupUi(null, uninstall: false);
    }

    private static int RunSetupUi(Role? role, bool uninstall)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new SetupForm(role, uninstall));
        return 0;
    }

    // Agent/Server'ın kendi Main'ini çağır (ikisi de üst düzey ifadelerle yazılmış).
    private static void RunEntryPoint(Assembly asm, string[] args)
    {
        try { asm.EntryPoint!.Invoke(null, new object[] { args }); }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        }
    }
}
