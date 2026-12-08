using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Khoilegram.Bridge
{
    static class Program
    {
#if DEBUG
        const string MUTEX_NAME = "TelegramBridgeMutex";
#else
        const string MUTEX_NAME = "Khoilegram.BridgeMutex";
#endif

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Mutex mutex = null;
            if (!Mutex.TryOpenExisting(MUTEX_NAME, out mutex))
            {
                mutex = new Mutex(false, MUTEX_NAME);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new BridgeApplicationContext());
                mutex.Close();
            }
        }
    }
}
