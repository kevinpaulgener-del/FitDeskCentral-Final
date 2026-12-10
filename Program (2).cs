using System;
using System.Windows.Forms;

namespace FitDeskCentral
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (!Pages.DataStore.LoadAll()) return; // members and plans come from MongoDB
            Application.Run(new LoginForm());
            
        }
    }
}