using System;
using System.Collections.Generic;
using System.IO;
using System.ServiceProcess;

namespace NetGuard.Service
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            ServiceOptions options = ServiceOptions.Parse(args);

            if (options.ConsoleMode)
            {
                return ConsoleHost.Run(options);
            }

            ServiceBase.Run(new NetGuardService());
            return 0;
        }
    }

    internal sealed class ServiceOptions
    {
        public bool ConsoleMode { get; set; }
        public bool DryRun { get; set; }
        public string DataDir { get; set; }
        public string Token { get; set; }

        public ServiceOptions()
        {
            DataDir = @"C:\ProgramData\NetGuard";
        }

        public static ServiceOptions Parse(string[] args)
        {
            var options = new ServiceOptions();
            if (args == null)
            {
                return options;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch ((arg ?? string.Empty).ToLowerInvariant())
                {
                    case "--console":
                    case "-c":
                        options.ConsoleMode = true;
                        break;
                    case "--dry-run":
                    case "--dryrun":
                        options.DryRun = true;
                        break;
                    case "--data":
                        if (i + 1 < args.Length)
                        {
                            options.DataDir = args[++i];
                        }

                        break;
                    case "--token":
                        if (i + 1 < args.Length)
                        {
                            options.Token = args[++i];
                        }

                        break;
                }
            }

            return options;
        }
    }

    internal static class ConsoleHost
    {
        public static int Run(ServiceOptions options)
        {
            Agent agent = null;
            try
            {
                ServiceConfig config = LoadOrCreateConfig(options);
                agent = new Agent(config, options.DataDir, options.DryRun);

                Console.WriteLine("NetGuard {0} - console mode (dryRun={1})", Protocol.Version, options.DryRun);
                Console.WriteLine("Data directory: {0}", options.DataDir);
                Console.WriteLine("Press Enter to stop.");
                Console.WriteLine();

                agent.Start(true);

                if (Console.IsInputRedirected)
                {
                    Console.WriteLine("Standard input is redirected; running until the process is terminated.");
                    System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
                }
                else
                {
                    Console.ReadLine();
                }

                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("NetGuard failed to start: " + exception);
                return 1;
            }
            finally
            {
                if (agent != null)
                {
                    agent.Dispose();
                }
            }
        }

        private static ServiceConfig LoadOrCreateConfig(ServiceOptions options)
        {
            Directory.CreateDirectory(options.DataDir);
            string path = Path.Combine(options.DataDir, "config.json");

            ServiceConfig config;
            if (File.Exists(path))
            {
                config = ServiceConfig.Load(path);
            }
            else
            {
                config = new ServiceConfig();
                Console.WriteLine("Config not found, creating a development config in {0}", path);
            }

            if (!string.IsNullOrEmpty(options.Token))
            {
                config.Token = options.Token;
            }

            if (string.IsNullOrEmpty(config.Token))
            {
                config.Token = "dev-token";
            }

            config.Save(path);
            return config;
        }
    }
}
