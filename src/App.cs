using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace MinimalStickyNotes
{
    public class StickyNotesApp : Application
    {
        private const string AutoStartRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutoStartValueName = "MinimalStickyNotes";

        private NotesStoreFile _store;
        private readonly Dictionary<string, StickyNoteWindow> _windows = new Dictionary<string, StickyNoteWindow>();
        private DispatcherTimer _saveTimer;

        private WinForms.NotifyIcon _trayIcon;
        private WinForms.ToolStripMenuItem _autoStartMenuItem;
        private DateTime _lastTrayClick = DateTime.MinValue;

        private Mutex _instanceMutex;
        private EventWaitHandle _activateEvent;
        private Thread _activationListenerThread;
        private volatile bool _isExiting;

        [STAThread]
        public static void Main(string[] args)
        {
            string scopeKey = ComputeScopeKey(AppDomain.CurrentDomain.BaseDirectory);
            string mutexName = "Local\\MinimalStickyNotes_Mutex_" + scopeKey;
            string eventName = "Local\\MinimalStickyNotes_Activate_" + scopeKey;

            bool createdNew;
            Mutex mutex = new Mutex(true, mutexName, out createdNew);
            if (!createdNew)
            {
                try
                {
                    EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(eventName);
                    existingEvent.Set();
                    existingEvent.Close();
                }
                catch { }
                mutex.Close();
                return;
            }

            EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
            try
            {
                StickyNotesApp app = new StickyNotesApp(mutex, activateEvent);
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Run();
            }
            finally
            {
                try { activateEvent.Close(); } catch { }
                try { mutex.ReleaseMutex(); } catch { }
                try { mutex.Close(); } catch { }
            }
        }

        public StickyNotesApp(Mutex mutex, EventWaitHandle activateEvent)
        {
            _instanceMutex = mutex;
            _activateEvent = activateEvent;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _saveTimer = new DispatcherTimer();
            _saveTimer.Interval = TimeSpan.FromMilliseconds(350);
            _saveTimer.Tick += delegate
            {
                _saveTimer.Stop();
                FlushSave();
            };

            SessionEnding += delegate { FlushSave(); };

            SetupTrayIcon();
            StartActivationListener();

            _store = NoteStorage.Load();
            if (_store.Notes.Count == 0)
            {
                CreateNewNote(null);
            }
            else
            {
                bool anyVisible = false;
                for (int i = 0; i < _store.Notes.Count; i++)
                {
                    NoteData data = _store.Notes[i];
                    if (!data.Hidden)
                    {
                        OpenNoteWindow(data, false);
                        anyVisible = true;
                    }
                }
                if (!anyVisible)
                {
                    // Reveal all notes if every note was hidden when launching the exe
                    ShowAllNotes();
                }
            }

            // Ensure notes.json is created immediately on first portable launch
            if (!File.Exists(NoteStorage.DataFilePath))
            {
                FlushSave();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _isExiting = true;
            try
            {
                if (_activateEvent != null) _activateEvent.Set();
            }
            catch { }

            FlushSave();

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            base.OnExit(e);
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new WinForms.NotifyIcon();
            _trayIcon.Text = "极简便签 · 单击唤出 / 双击新建";

            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                _trayIcon.Icon = Icon.ExtractAssociatedIcon(exePath);
            }
            catch
            {
                _trayIcon.Icon = SystemIcons.Application;
            }

            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei UI", 9.0f);
            menu.BackColor = Color.FromArgb(252, 250, 245);
            menu.ForeColor = Color.FromArgb(45, 42, 38);

            WinForms.ToolStripMenuItem newItem = new WinForms.ToolStripMenuItem("新建便签");
            newItem.Font = new Font("Microsoft YaHei UI", 9.0f, System.Drawing.FontStyle.Bold);
            newItem.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { CreateNewNote(null); })); };

            WinForms.ToolStripMenuItem showAllItem = new WinForms.ToolStripMenuItem("显示并展开全部");
            showAllItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShowAllNotes)); };

            WinForms.ToolStripMenuItem collapseAllItem = new WinForms.ToolStripMenuItem("全部收起至右侧");
            collapseAllItem.Click += delegate { Dispatcher.BeginInvoke(new Action(CollapseAllNotes)); };

            WinForms.ToolStripMenuItem hideAllItem = new WinForms.ToolStripMenuItem("完全隐藏至托盘");
            hideAllItem.Click += delegate { Dispatcher.BeginInvoke(new Action(HideAllNotes)); };

            _autoStartMenuItem = new WinForms.ToolStripMenuItem("开机自启动");
            _autoStartMenuItem.CheckOnClick = false;
            _autoStartMenuItem.Checked = IsAutoStartEnabled();
            _autoStartMenuItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ToggleAutoStart)); };

            WinForms.ToolStripMenuItem openDirItem = new WinForms.ToolStripMenuItem("打开数据目录");
            openDirItem.Click += delegate { OpenDataDirectory(); };

            WinForms.ToolStripMenuItem exitItem = new WinForms.ToolStripMenuItem("退出");
            exitItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShutdownApp)); };

            menu.Items.Add(newItem);
            menu.Items.Add(showAllItem);
            menu.Items.Add(collapseAllItem);
            menu.Items.Add(hideAllItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(_autoStartMenuItem);
            menu.Items.Add(openDirItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.MouseClick += delegate(object sender, WinForms.MouseEventArgs e)
            {
                if (e.Button == WinForms.MouseButtons.Left)
                {
                    DateTime now = DateTime.UtcNow;
                    if ((now - _lastTrayClick).TotalMilliseconds < 320)
                    {
                        _lastTrayClick = DateTime.MinValue;
                        Dispatcher.BeginInvoke(new Action(delegate { CreateNewNote(null); }));
                    }
                    else
                    {
                        _lastTrayClick = now;
                        Dispatcher.BeginInvoke(new Action(BringAllNotesToFront));
                    }
                }
            };

            _trayIcon.Visible = true;
        }

        private void StartActivationListener()
        {
            _activationListenerThread = new Thread(delegate()
            {
                while (!_isExiting)
                {
                    try
                    {
                        _activateEvent.WaitOne();
                        if (_isExiting) break;
                        Dispatcher.BeginInvoke(new Action(BringAllNotesToFront));
                    }
                    catch
                    {
                        break;
                    }
                }
            });
            _activationListenerThread.IsBackground = true;
            _activationListenerThread.Start();
        }

        private StickyNoteWindow OpenNoteWindow(NoteData data, bool focus)
        {
            StickyNoteWindow existing;
            if (_windows.TryGetValue(data.Id, out existing))
            {
                existing.Show();
                existing.Activate();
                if (focus) existing.FocusEditor();
                return existing;
            }

            StickyNoteWindow win = new StickyNoteWindow(data);
            win.Changed += OnNoteChanged;
            win.NewNoteRequested += OnNewNoteRequested;
            win.DeleteRequested += OnDeleteNoteRequested;
            win.HideRequested += OnHideNoteRequested;
            _windows[data.Id] = win;
            win.Show();
            if (focus)
            {
                win.Activate();
                win.FocusEditor();
            }
            return win;
        }

        private void CreateNewNote(StickyNoteWindow sourceWindow)
        {
            NoteData note = new NoteData();
            Rect work = SystemParameters.WorkArea;

            if (sourceWindow != null)
            {
                note.ThemeId = sourceWindow.Data.ThemeId;
                note.Opacity = sourceWindow.Data.Opacity;
                note.FontSize = sourceWindow.Data.FontSize;
                note.Width = sourceWindow.Data.Width;
                note.Height = sourceWindow.Data.Height;
                note.Left = sourceWindow.Left + 28;
                note.Top = sourceWindow.Top + 28;

                if (note.Left + note.Width > work.Right - 10) note.Left = work.Left + 48;
                if (note.Top + note.Height > work.Bottom - 10) note.Top = work.Top + 48;
            }
            else
            {
                int offset = (_store.Notes.Count % 6) * 26;
                note.Height = Math.Max(520, Math.Min(700, work.Height - 90));
                note.Left = Math.Max(work.Left + 32, work.Right - note.Width - 40 - offset);
                note.Top = work.Top + Math.Max(20, (work.Height - note.Height) / 2.0) + offset;
            }

            _store.Notes.Add(note);
            OpenNoteWindow(note, true);
            FlushSave();
        }

        private void OnNoteChanged(StickyNoteWindow win)
        {
            ScheduleSave();
        }

        private void OnNewNoteRequested(StickyNoteWindow source)
        {
            CreateNewNote(source);
        }

        private void OnHideNoteRequested(StickyNoteWindow win)
        {
            win.Data.Hidden = true;
            win.Hide();
            ScheduleSave();
        }

        private void OnDeleteNoteRequested(StickyNoteWindow win)
        {
            string id = win.Data.Id;
            _windows.Remove(id);
            _store.Notes.Remove(win.Data);
            win.Close();

            if (_store.Notes.Count == 0)
            {
                // Keep a clean fresh note ready if user deleted the very last one? Or stay in tray?
                // Staying quietly in tray while notifying via tooltip is clean; user can click tray anytime.
                FlushSave();
                return;
            }
            FlushSave();
        }

        private void BringAllNotesToFront()
        {
            if (_store.Notes.Count == 0)
            {
                CreateNewNote(null);
                return;
            }

            bool anyShown = false;
            for (int i = 0; i < _store.Notes.Count; i++)
            {
                NoteData data = _store.Notes[i];
                if (!data.Hidden)
                {
                    StickyNoteWindow win = OpenNoteWindow(data, false);
                    if (data.Collapsed) win.ExpandFromRightEdge();
                    RestoreAndActivate(win);
                    anyShown = true;
                }
            }

            if (!anyShown)
            {
                ShowAllNotes();
            }
        }

        private void ShowAllNotes()
        {
            if (_store.Notes.Count == 0)
            {
                CreateNewNote(null);
                return;
            }

            for (int i = 0; i < _store.Notes.Count; i++)
            {
                NoteData data = _store.Notes[i];
                data.Hidden = false;
                StickyNoteWindow win = OpenNoteWindow(data, false);
                if (data.Collapsed) win.ExpandFromRightEdge();
                RestoreAndActivate(win);
            }
            ScheduleSave();
        }

        private void CollapseAllNotes()
        {
            for (int i = 0; i < _store.Notes.Count; i++)
            {
                NoteData data = _store.Notes[i];
                if (data.Hidden) continue;
                StickyNoteWindow win;
                if (_windows.TryGetValue(data.Id, out win))
                {
                    win.CollapseToRightEdge();
                }
            }
        }

        private void HideAllNotes()
        {
            for (int i = 0; i < _store.Notes.Count; i++)
            {
                NoteData data = _store.Notes[i];
                data.Hidden = true;
                StickyNoteWindow win;
                if (_windows.TryGetValue(data.Id, out win))
                {
                    win.Hide();
                }
            }
            ScheduleSave();
        }

        private static void RestoreAndActivate(StickyNoteWindow win)
        {
            if (!win.IsVisible) win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            if (!win.Topmost)
            {
                win.Topmost = true;
                win.Topmost = false;
            }
            win.Activate();
        }

        private void ScheduleSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void FlushSave()
        {
            if (_store == null) return;
            try
            {
                NoteStorage.Save(_store);
            }
            catch { }
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStartRegPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AutoStartValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        private void ToggleAutoStart()
        {
            try
            {
                bool enable = !IsAutoStartEnabled();
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStartRegPath, true))
                {
                    if (key != null)
                    {
                        if (enable)
                        {
                            string exePath = Assembly.GetExecutingAssembly().Location;
                            key.SetValue(AutoStartValueName, "\"" + exePath + "\"");
                        }
                        else
                        {
                            key.DeleteValue(AutoStartValueName, false);
                        }
                    }
                }
                if (_autoStartMenuItem != null)
                {
                    _autoStartMenuItem.Checked = IsAutoStartEnabled();
                }
            }
            catch { }
        }

        private static void OpenDataDirectory()
        {
            try
            {
                Process.Start("explorer.exe", NoteStorage.DataDirectory);
            }
            catch { }
        }

        private void ShutdownApp()
        {
            FlushSave();
            List<StickyNoteWindow> wins = new List<StickyNoteWindow>(_windows.Values);
            _windows.Clear();
            for (int i = 0; i < wins.Count; i++)
            {
                try { wins[i].Close(); } catch { }
            }
            Shutdown();
        }

        private static string ComputeScopeKey(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes((input ?? string.Empty).ToLowerInvariant()));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }
    }
}
