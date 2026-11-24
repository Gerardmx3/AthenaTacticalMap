using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace AthenaTacticalMap.Services
{
    public class ServicioArma
    {
        // Este nombre DEBE coincidir con el PIPE_NAME de Rust
        private const string PipeName = "metis_pipe";
        private readonly object _listenerLock = new();
        private CancellationTokenSource? _listenerCancellation;
        private NamedPipeServerStream? _activePipe;
        private Task? _listenerTask;

        public event Action<string>? DatosRecibidos;
        public event Action? ServidorIniciado;

        public void Iniciar()
        {
            lock (_listenerLock)
            {
                if (_listenerTask is { IsCompleted: false })
                {
                    return;
                }

                _listenerCancellation?.Dispose();
                var cancellation = new CancellationTokenSource();
                _listenerCancellation = cancellation;
                _listenerTask = Task.Run(() => EscucharAsync(cancellation.Token));
            }
        }

        public async Task ReiniciarAsync()
        {
            Task? tareaAnterior;
            CancellationTokenSource? cancelacionAnterior;

            lock (_listenerLock)
            {
                cancelacionAnterior = _listenerCancellation;
                tareaAnterior = _listenerTask;
                cancelacionAnterior?.Cancel();
                _activePipe?.Dispose();
            }

            if (tareaAnterior != null)
            {
                await tareaAnterior;
            }

            lock (_listenerLock)
            {
                if (ReferenceEquals(_listenerCancellation, cancelacionAnterior))
                {
                    _listenerCancellation?.Dispose();
                    _listenerCancellation = null;
                    _listenerTask = null;
                    _activePipe = null;
                }
            }

            Iniciar();
        }

        public void Detener()
        {
            lock (_listenerLock)
            {
                _listenerCancellation?.Cancel();
                _activePipe?.Dispose();
            }
        }

        private async Task EscucharAsync(CancellationToken cancellationToken)
        {
            bool notificadoQueEscucha = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                NamedPipeServerStream? pipeServer = null;
                try
                {
                    var pipeSecurity = new PipeSecurity();
                    var localSystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                    var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                    var authenticatedUsersSid = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
                    pipeSecurity.AddAccessRule(new PipeAccessRule(localSystemSid, PipeAccessRights.FullControl, AccessControlType.Allow));
                    pipeSecurity.AddAccessRule(new PipeAccessRule(adminsSid, PipeAccessRights.FullControl, AccessControlType.Allow));
                    pipeSecurity.AddAccessRule(new PipeAccessRule(authenticatedUsersSid, PipeAccessRights.ReadWrite, AccessControlType.Allow));

                    pipeServer = NamedPipeServerStreamAcl.Create(
                        PipeName,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        0, 0,
                        pipeSecurity,
                        HandleInheritability.None);

                    lock (_listenerLock)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            pipeServer.Dispose();
                            break;
                        }
                        _activePipe = pipeServer;
                    }

                    if (!notificadoQueEscucha)
                    {
                        Application.Current.Dispatcher.Invoke(() => ServidorIniciado?.Invoke());
                        notificadoQueEscucha = true;
                    }

                    await pipeServer.WaitForConnectionAsync(cancellationToken);
                    using var reader = new StreamReader(pipeServer, Encoding.UTF8);
                    string? line = await reader.ReadLineAsync(cancellationToken);
                    if (line != null && !cancellationToken.IsCancellationRequested)
                    {
                        Application.Current.Dispatcher.Invoke(() => DatosRecibidos?.Invoke(line));
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[METIS - ERROR PIPE] {ex.Message}");
                    try
                    {
                        await Task.Delay(500, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                }
                finally
                {
                    lock (_listenerLock)
                    {
                        if (ReferenceEquals(_activePipe, pipeServer))
                        {
                            _activePipe = null;
                        }
                    }
                    pipeServer?.Dispose();
                }
            }
        }
    }
}