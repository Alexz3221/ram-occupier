# RAM Occupier

A Windows desktop app for giving spare RAM something to do.

1. Clone or download this repository on Windows.
2. Open `Start Ram Occupier.cmd`.
3. Choose a target and click **Start**. Click **Stop** or close the window to release the memory.

The launcher uses Windows PowerShell and Windows Forms. It needs no installation, administrator access, or .NET SDK.

The target is total system RAM usage, including Windows and your other apps. It starts at 90% and goes up to 95%. The app allocates memory in 32 MiB blocks, aims to leave at least 1 GiB of physical RAM and 1 GiB of commit capacity available, and releases blocks when usage rises. The target is approximate because Windows and other apps can change memory usage at any time. Windows can reclaim or page out the app's memory, so its allocation and its physical RAM usage can differ.

At 100% usage, even a small allocation can force Windows to reclaim memory or page data to disk, which can make the system sluggish. Task Manager's **Performance → Memory** view shows how much RAM Windows has available and how much it uses for caching.
