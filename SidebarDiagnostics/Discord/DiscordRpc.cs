using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SidebarDiagnostics.Discord
{
    /// <summary>Discordクライアントとの名前付きパイプ通信。UIスレッドから使う。</summary>
    internal sealed class DiscordRpc : IDisposable
    {
        private readonly Dictionary<string, TaskCompletionSource<JObject>> _waiting = new Dictionary<string, TaskCompletionSource<JObject>>();
        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        private readonly TaskCompletionSource<bool> _ready = new TaskCompletionSource<bool>();
        private readonly TaskCompletionSource<bool> _closed = new TaskCompletionSource<bool>();
        private NamedPipeClientStream _pipe;
        private bool _disposed;

        public event Action<string, JObject> EventReceived;

        public Task Closed { get { return _closed.Task; } }

        public async Task<bool> ConnectAsync(string clientId)
        {
            _pipe = await Task.Run(() => OpenPipe());

            if (_pipe == null)
            {
                return false;
            }

            Task _reading = ReadLoop();
            await Send(0, new JObject { ["v"] = 1, ["client_id"] = clientId });

            if (await Task.WhenAny(_ready.Task, _closed.Task, Task.Delay(10000)) != _ready.Task)
            {
                throw new IOException("Discordに接続できません。Application IDを確認してください");
            }

            return true;
        }

        private static NamedPipeClientStream OpenPipe()
        {
            for (int i = 0; i < 10; i++)
            {
                NamedPipeClientStream _candidate = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);

                try
                {
                    _candidate.Connect(200);
                    return _candidate;
                }
                catch (Exception)
                {
                    _candidate.Dispose();
                }
            }

            return null;
        }

        public async Task<JObject> Request(string command, JObject args, string evt = null, int timeoutMs = 15000)
        {
            string _nonce = Guid.NewGuid().ToString();
            JObject _request = new JObject { ["cmd"] = command, ["args"] = args ?? new JObject(), ["nonce"] = _nonce };

            if (evt != null)
            {
                _request["evt"] = evt;
            }

            TaskCompletionSource<JObject> _response = new TaskCompletionSource<JObject>();
            _waiting[_nonce] = _response;

            try
            {
                await Send(1, _request);

                if (await Task.WhenAny(_response.Task, _closed.Task, Task.Delay(timeoutMs)) != _response.Task)
                {
                    throw new IOException(command + " の応答がありません");
                }

                JObject _message = _response.Task.Result;

                if ((string)_message["evt"] == "ERROR")
                {
                    throw new DiscordException((string)_message.SelectToken("data.message"));
                }

                return _message["data"] as JObject;
            }
            finally
            {
                _waiting.Remove(_nonce);
            }
        }

        private async Task Send(int opcode, JObject payload)
        {
            byte[] _body = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            byte[] _packet = new byte[8 + _body.Length];
            BitConverter.GetBytes(opcode).CopyTo(_packet, 0);
            BitConverter.GetBytes(_body.Length).CopyTo(_packet, 4);
            _body.CopyTo(_packet, 8);

            await _writeLock.WaitAsync();

            try
            {
                await _pipe.WriteAsync(_packet, 0, _packet.Length);
                await _pipe.FlushAsync();
            }
            finally
            {
                _writeLock.Release();
            }
        }

        private async Task ReadLoop()
        {
            try
            {
                byte[] _header = new byte[8];

                while (!_disposed)
                {
                    await ReadExact(_header);

                    int _opcode = BitConverter.ToInt32(_header, 0);
                    int _length = BitConverter.ToInt32(_header, 4);

                    if (_length < 0 || _length > 16 * 1024 * 1024)
                    {
                        break;
                    }

                    byte[] _body = new byte[_length];
                    await ReadExact(_body);

                    JObject _message = Parse(Encoding.UTF8.GetString(_body));

                    if (_opcode == 2)
                    {
                        break;
                    }

                    if (_opcode == 3)
                    {
                        await Send(4, _message);
                        continue;
                    }

                    Dispatch(_message);
                }
            }
            catch (Exception)
            {
                // 切断。呼び出し側が再接続する。
            }
            finally
            {
                _closed.TrySetResult(true);
            }
        }

        private void Dispatch(JObject message)
        {
            string _nonce = (string)message["nonce"];
            string _event = (string)message["evt"];
            TaskCompletionSource<JObject> _response;

            if (_nonce != null && _waiting.TryGetValue(_nonce, out _response))
            {
                _response.TrySetResult(message);
            }
            else if (_event == "READY")
            {
                _ready.TrySetResult(true);
            }
            else if (_event != null)
            {
                EventReceived?.Invoke(_event, message["data"] as JObject);
            }
        }

        private async Task ReadExact(byte[] buffer)
        {
            int _offset = 0;

            while (_offset < buffer.Length)
            {
                int _read = await _pipe.ReadAsync(buffer, _offset, buffer.Length - _offset);

                if (_read == 0)
                {
                    throw new EndOfStreamException();
                }

                _offset += _read;
            }
        }

        internal static JObject Parse(string json)
        {
            using (JsonTextReader _reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                return JObject.Load(_reader);
            }
        }

        public void Dispose()
        {
            _disposed = true;
            EventReceived = null;
            _pipe?.Dispose();
            _closed.TrySetResult(true);
        }
    }

    internal sealed class DiscordException : Exception
    {
        public DiscordException(string message) : base(message) { }
    }
}
