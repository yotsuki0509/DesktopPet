namespace DesktopPet;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool updated = Updater.AfterUpdate(args); // 先等舊版結束，才拿得到單一執行個體鎖
        using var mutex = new Mutex(true, @"Local\DesktopPet.SingleInstance", out bool first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DesktopPet.Show");
        if (!first) { showSignal.Set(); return; } // 已在執行：叫出（可能隱藏中的）寵物
        ApplicationConfiguration.Initialize();
        Application.SetDefaultFont(new Font("Microsoft JhengHei UI", 10f));
        Application.SetColorMode(SystemColorMode.System);
        var pet = new PetForm(Settings.Load());
        ThreadPool.RegisterWaitForSingleObject(showSignal,
            (_, _) => { if (pet.IsHandleCreated) pet.BeginInvoke(() => pet.SetShown(true)); }, null, -1, false);
        if (updated)
            pet.Shown += (_, _) => pet.BeginInvoke(() =>
                MessageBox.Show($"已更新到 v{Updater.Current}。", "桌面寵物", MessageBoxButtons.OK, MessageBoxIcon.Information));
        Application.Run(pet);
    }
}
