using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("FlowRecorder")]
[assembly: AssemblyProduct("FlowRecorder")]
[assembly: AssemblyDescription("流程录制器 · Windows 鼠标与控制键自动化")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace FlowRecorder
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 1 && args[0] == "--self-test")
                {
                    Application.EnableVisualStyles();
                    var task = new TaskDefinition { Steps = { new Step { X = 10, Y = 10 } } };
                    task.Validate();
                    using (var editor = new TaskEditor(task, "FlowRecorder", delegate { }))
                    {
                        editor.PerformLayout();
                        if (editor.Controls.Count == 0) return 2;
                    }
                    return 0;
                }
                if (args.Length > 1) throw new ArgumentException("用法：FlowRecorder.exe [窗口程序的完整路径]");
                PanelApp.Run(args.Length == 0 ? "" : Path.GetFullPath(args[0]),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                return 0;
            }
            catch (Exception error)
            {
                if (args.Length == 1 && args[0] == "--self-test") return 1;
                MessageBox.Show(error.GetBaseException().Message, "FlowRecorder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
