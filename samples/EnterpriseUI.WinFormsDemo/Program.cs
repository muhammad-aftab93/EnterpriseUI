using System;
using System.Windows.Forms;
using EnterpriseUI.WinFormsDemo.Infrastructure;

namespace EnterpriseUI.WinFormsDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length == 2 && args[0] == "--verify-demo")
            return DemoVerification.Run(Path.GetFullPath(args[1]));

        if (args.Length == 2 && args[0] == "--verify-themes")
        {
            try
            {
                ThemeVerification.RunAsync(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
                return 0;
            }
            catch (Exception exception)
            {
                Directory.CreateDirectory(Path.GetFullPath(args[1]));
                File.WriteAllText(Path.Combine(Path.GetFullPath(args[1]), "failure.txt"), exception.ToString());
                return 1;
            }
        }

        if (args.Length == 2 && args[0] == "--verify-styles")
        {
            var directory = Path.GetFullPath(args[1]);
            Modules.StyleGalleryView.VerifyAsync(directory, () => EnterpriseUI.Theming.ThemeManager.Instance.AvailableThemes.Select(theme => theme.Name).ToArray()).GetAwaiter().GetResult();
            return 0;
        }

        if (args.Length >= 2 && args[0] == "--shoot-parity")
        {
            var directory = Path.GetFullPath(args[1]);
            var themeName = args.Length > 2 ? args[2] : "Fluent-Light";
            EnterpriseUI.Theming.ThemeManager.Instance.ApplyTheme(themeName);
            using var host = new Form { ClientSize = new Size(1300, 800), StartPosition = FormStartPosition.Manual, Location = new Point(-2000, 0), ShowInTaskbar = false };
            using var editors = new Modules.EditorsParityDemoView(Infrastructure.DemoMetadataRegistry.GetById("editors-parity-suite"));
            using var documents = new Modules.DocumentsParityDemoView(Infrastructure.DemoMetadataRegistry.GetById("documents-parity-suite"));
            host.Shown += async (_, _) =>
            {
                try
                {
                    host.Controls.Add(editors);
                    await editors.CapturePagesAsync(directory, "editors-" + themeName);
                    host.Controls.Remove(editors);
                    host.Controls.Add(documents);
                    await documents.CapturePagesAsync(directory, "documents-" + themeName);
                }
                finally { host.Close(); }
            };
            Application.Run(host);
            return 0;
        }

        // Tooling mode: regenerate docs/Grid from the workshop pages and the feature catalog.
        if (args.Length == 2 && args[0] == "--generate-grid-docs")
        {
            var count = GridDocGenerator.GenerateAll(args[1]);
            Console.WriteLine($"Generated {count} DataGrid documentation pages in {args[1]}");
            return 0;
        }

        Application.Run(new MainForm());
        return 0;
    }
}
