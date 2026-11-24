using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using AthenaTacticalMap.Services;
using AthenaTacticalMap.Views;

namespace AthenaTacticalMap
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            AppLogger.Info($"Aplicación iniciada. Versión: {GetType().Assembly.GetName().Version}; log: {AppLogger.LogFilePath}");

            var gestorPerfil = new GestorPerfil();

            if (gestorPerfil.ExistePerfil())
            {
                new MainWindow(gestorPerfil.CargarPerfil()).Show();
            }
            else
            {
                new VentanaInicio().Show();
            }
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLogger.Error("Excepción no controlada en el hilo de interfaz.", e.Exception);
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception exception)
            {
                AppLogger.Error($"Excepción no controlada del proceso. IsTerminating={e.IsTerminating}.", exception);
            }
            else
            {
                AppLogger.Error($"Excepción no controlada del proceso. IsTerminating={e.IsTerminating}; detalle={e.ExceptionObject}");
            }
        }

        private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            AppLogger.Error("Excepción no observada de una tarea en segundo plano.", e.Exception);
        }
    }
}