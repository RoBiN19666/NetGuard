using System;
using System.IO;
using System.ServiceProcess;

namespace NetGuard.Service
{
    public sealed class NetGuardService : ServiceBase
    {
        private Agent _agent;

        public NetGuardService()
        {
            ServiceName = "NetGuard";
            CanStop = true;
            CanShutdown = true;
            CanPauseAndContinue = false;
            AutoLog = true;
        }

        protected override void OnStart(string[] args)
        {
            try
            {
                _agent = Agent.CreateDefault(false);
                _agent.Start(false);
            }
            catch (Exception exception)
            {
                TryWriteStartupError(exception);
                throw;
            }
        }

        protected override void OnStop()
        {
            if (_agent != null)
            {
                _agent.Dispose();
                _agent = null;
            }
        }

        protected override void OnShutdown()
        {
            OnStop();
        }

        private static void TryWriteStartupError(Exception exception)
        {
            try
            {
                string directory = @"C:\ProgramData\NetGuard\logs";
                Directory.CreateDirectory(directory);
                File.AppendAllText(
                    Path.Combine(directory, "startup-error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + exception + Environment.NewLine);
            }
            catch
            {
                // nothing else we can do
            }
        }
    }
}
