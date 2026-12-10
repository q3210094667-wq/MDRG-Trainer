using System;
using System.Windows;
using System.Windows.Threading;

namespace MdrgTrainer
{
    public partial class App : Application
    {
        private static System.Threading.Mutex _single;

        protected override void OnStartup(StartupEventArgs e)
        {
            bool isNew = false;
            try
            {
                _single = new System.Threading.Mutex(true, "MdrgTrainer_SingleInstance_v1", out isNew);
            }
            catch { isNew = true; }

            if (!isNew)
            {
                MessageBox.Show("修改器已经在运行了。请切换到已经打开的窗口，或先关闭它再启动。",
                    "MDRG 修改器", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }

            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;
            AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
            {
                try { System.IO.File.AppendAllText(LogPath, ex.ExceptionObject?.ToString() + "\n"); } catch { }
            };
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    int n = GameSession.GameProcessIds().Count;
                    if (n > 1 && MainWindow is MainWindow mw)
                        mw.ShowToast("检测到 " + n + " 个游戏进程：修改器只能接管其中一个，请关掉多余窗口", false);
                }
                catch { }
            }), DispatcherPriority.ApplicationIdle);
        }

        /// <summary>日志固定写在 exe 同目录，避免从别处启动时跑到当前工作目录。</summary>
        internal static string LogPath
        {
            get
            {
                try { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "trainer_error.log"); }
                catch { return "trainer_error.log"; }
            }
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                System.IO.File.AppendAllText(LogPath,
                    DateTime.Now + "  " + e.Exception + Environment.NewLine);
            }
            catch { }
            e.Handled = true;
            if (MainWindow is MainWindow mw) mw.ShowToast("操作异常：" + e.Exception.Message, false);
        }
    }
}