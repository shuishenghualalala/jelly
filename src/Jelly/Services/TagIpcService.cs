using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Jelly.Services;

/// <summary>
/// Lightweight local pipe so Explorer right-click invocations notify the running Jelly instance.
/// </summary>
public sealed class TagIpcService : IDisposable
{
    const string PipeName = "Jelly.IpcPipe.v1";

    readonly CancellationTokenSource _cts = new();

    public event Action<string>? MessageReceived;

    public void StartServer()
    {
        Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        PipeName, PipeDirection.In, 1, PipeTransmissionMode.Message, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(_cts.Token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    string? msg = await reader.ReadToEndAsync();
                    if (!string.IsNullOrWhiteSpace(msg))
                        MessageReceived?.Invoke(msg.Trim());
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(150);
                }
            }
        });
    }

    public static bool TrySend(string message, int timeoutMs = 450)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(timeoutMs);
            byte[] bytes = Encoding.UTF8.GetBytes(message);
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        _cts.Dispose();
    }
}
