// SPDX-License-Identifier: AGPL-3.0-only

using Velopack;

namespace CouchSubs.App;

public static class Program
{
    /// <summary>
    /// Velopack kurulum, güncelleme ve kaldırma sırasında uygulamayı kısa süreli çağırır; bu kancalar WPF başlamadan
    /// işlenip çıkılır. Normal açılışta hiçbir şey yapmadan döner.
    /// </summary>
    [STAThread]
    public static void Main()
    {
        var args = Environment.GetCommandLineArgs()[1..];
        if (args is ["--speaker-worker"])
        {
            Environment.ExitCode = Services.IsolatedSpeakerWorker.Run();
            return;
        }
        if (args is ["--gta-speaker-reference", var action, var bank, var character, .. var waves])
        {
            Environment.ExitCode = Services.GtaSpeakerReferenceImport.Run(action, character, waves, bank);
            return;
        }
        VelopackApp.Build().Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
