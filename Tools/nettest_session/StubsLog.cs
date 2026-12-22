// B320: stand-ins for the log of a match (NetLog, ExperimentTelemetryRecorder), as far as the session code speaks to it. The results
// of a Turing test go to NetLogs in the folder of the PC here, where the test reads them.
using System.IO;
using System.Text;
using System.Threading;

namespace LR2.World
{
    public static class ExperimentTelemetryRecorder
    {
        public static string CliOutputRoot = "";
        public static void WaitForPendingWrite() { }
    }
}

namespace LR2.Net
{
    internal sealed class NetLog
    {
        private static int _sessions;
        public static NetLog Current => null;
        public string match = "";
        public bool Met(int id) => false;
        public static string NewSession() => "test_" + Interlocked.Increment(ref _sessions);
        public static string Shown(string path) => Path.GetFileName(path);
        public void AppendToMatch(string kind, string firstLine, string lines) { }

        public static string NewSessionFile(string session, string name, string firstLine)
        {
            string dir = Path.Combine(UnityEngine.Application.persistentDataPath, "NetLogs");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, name);
            File.WriteAllText(path, firstLine, new UTF8Encoding(false));
            return path;
        }
    }
}
