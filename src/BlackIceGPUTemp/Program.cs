using System;
using System.Threading;
using System.Threading.Tasks;
using WinFormsApplication = System.Windows.Forms.Application;
using BlackIceGPUTemp.Application;
using BlackIceGPUTemp.Logging;
using BlackIceGPUTemp.Monitoring;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("BlackIceGPUTemp.Tests")]

namespace BlackIceGPUTemp
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\BlackIceGPUTemp.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                try
                {
                    SetupExceptionHandlers();

                    WinFormsApplication.EnableVisualStyles();
                    WinFormsApplication.SetCompatibleTextRenderingDefault(false);

                    var providerFactory = new AmdGpuProviderFactory();
                    var monitoringSessionFactory = new GpuMonitoringSessionFactory(providerFactory);
                    var context = new BlackIceGPUTempApplicationContext(monitoringSessionFactory);

                    WinFormsApplication.Run(context);
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        private static void SetupExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                try
                {
                    if (args.ExceptionObject is Exception ex)
                    {
                        Logger.LogError("Unhandled exception", ex);
                    }
                    else
                    {
                        Logger.LogError($"Unhandled exception: {args.ExceptionObject}");
                    }
                }
                catch
                {
                }
            };

            WinFormsApplication.ThreadException += (sender, args) =>
            {
                try
                {
                    Logger.LogError("Unhandled thread exception", args.Exception);
                }
                catch
                {
                }
            };

            TaskScheduler.UnobservedTaskException += (sender, args) =>
            {
                try
                {
                    Logger.LogError("Unobserved task exception", args.Exception);
                }
                catch
                {
                }
                finally
                {
                    args.SetObserved();
                }
            };
        }
    }
}