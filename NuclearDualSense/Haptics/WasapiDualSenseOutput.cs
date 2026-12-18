using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

namespace NuclearDualSense.Haptics
{
    internal sealed class WasapiDualSenseOutput : IDisposable
    {
        private const int DeviceInvalidated = unchecked((int)0x88890004);
        private const int Render = 0;
        private const uint DeviceStateActive = 1;
        private const uint ClsctxInprocServer = 1;
        private const uint CoInitMultithreaded = 0;
        private const int ShareModeShared = 0;
        private const uint BufferSilent = 2;
        private const long BufferDuration = 250_000; // 25 ms in 100 ns units.
        private const ushort VtLpwstr = 31;
        private static readonly Guid EnumeratorClass = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid PcmSubtype = new Guid("00000001-0000-0010-8000-00AA00389B71");
        private static readonly Guid FloatSubtype = new Guid("00000003-0000-0010-8000-00AA00389B71");
        private static readonly PropertyKey FriendlyName = new PropertyKey
        {
            FormatId = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            PropertyId = 14
        };

        private readonly HapticsSynth synth;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly Thread worker;
        private readonly ConcurrentQueue<(bool Warning, string Message)> messages =
            new ConcurrentQueue<(bool Warning, string Message)>();
        private volatile bool streaming;
        private bool disposed;
        private string? lastWarning; // Only the worker reads or writes this.

        internal WasapiDualSenseOutput(HapticsSynth synth)
        {
            this.synth = synth;
            worker = new Thread(Run) { IsBackground = true, Name = "DualSense USB haptics" };
            try { worker.Start(); }
            catch
            {
                stop.Dispose();
                throw;
            }
        }

        internal bool IsStreaming => streaming;

        internal bool TryReadMessage(out (bool Warning, string Message) message)
            => messages.TryDequeue(out message);

        internal void Stop() => Dispose();

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stop.Set();
            worker.Join();
            stop.Dispose();
        }

        private void Run()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
            try
            {
                Check(CoInitializeEx(IntPtr.Zero, CoInitMultithreaded));
                try
                {
                    while (!stop.WaitOne(0))
                    {
                        try
                        {
                            synth.ResetPlayback();
                            RenderEndpoint();
                        }
                        catch (Exception error)
                        {
                            if (stop.WaitOne(0)) return;
                            if (error.HResult == DeviceInvalidated)
                                Warn("Windows disconnected or reconfigured the DualSense audio endpoint. Retrying.");
                            else
                                Warn($"WASAPI failed (0x{error.HResult:X8}): {error.Message} Retrying.");
                        }
                        if (stop.WaitOne(3000)) return;
                    }
                }
                finally { CoUninitialize(); }
            }
            catch (Exception error)
            {
                Warn($"Could not initialize Windows audio (0x{error.HResult:X8}): {error.Message}");
            }
        }

        private void RenderEndpoint()
        {
            IMMDeviceEnumerator? enumerator = null;
            IMMDeviceCollection? collection = null;
            string? rejected = null;
            try
            {
                var clsid = EnumeratorClass;
                var iid = typeof(IMMDeviceEnumerator).GUID;
                Check(CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxInprocServer, ref iid, out enumerator));
                Check(enumerator.EnumAudioEndpoints(Render, DeviceStateActive, out collection));
                Check(collection.GetCount(out uint count));
                for (uint index = 0; index < count && !stop.WaitOne(0); index++)
                {
                    if (collection.Item(index, out IMMDevice device) < 0) continue;
                    try
                    {
                        string? name = ReadFriendlyName(device);
                        if (name == null || (name.IndexOf("Wireless Controller", StringComparison.OrdinalIgnoreCase) < 0
                            && name.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) < 0)) continue;

                        bool started = false;
                        try
                        {
                            string? reason = RenderDevice(device, name, ref started);
                            if (reason == null) return;
                            rejected ??= reason;
                        }
                        catch (Exception error) when (error.HResult != DeviceInvalidated && !started)
                        {
                            // Try another matching endpoint if this candidate could not open.
                            rejected ??= $"{name}: WASAPI failed (0x{error.HResult:X8}): {error.Message}";
                        }
                    }
                    finally { Release(device); }
                }
                if (!stop.WaitOne(0))
                    Warn(rejected ?? "No active DualSense USB audio endpoint found. Retrying.");
            }
            finally
            {
                Release(collection);
                Release(enumerator);
            }
        }

        private string? RenderDevice(IMMDevice device, string name, ref bool started)
        {
            object? clientObject = null;
            object? renderObject = null;
            IAudioClient? client = null;
            IntPtr mix = IntPtr.Zero;
            try
            {
                var iid = typeof(IAudioClient).GUID;
                Check(device.Activate(ref iid, ClsctxInprocServer, IntPtr.Zero, out clientObject));
                client = (IAudioClient)clientObject;
                Check(client.GetMixFormat(out mix));
                var format = Marshal.PtrToStructure<WaveFormat>(mix);
                bool extensible = format.Tag == 0xFFFE && format.ExtraBytes >= 22;
                Guid subtype = extensible ? Marshal.PtrToStructure<Guid>(IntPtr.Add(mix, 24)) : Guid.Empty;
                bool isFloat = extensible ? subtype == FloatSubtype : format.Tag == 3;
                bool isPcm = extensible ? subtype == PcmSubtype : format.Tag == 1;
                string encoding = isFloat ? "IEEE float" : isPcm ? "PCM" : $"unknown format 0x{format.Tag:X4}";
                string description = $"{name}: {format.Channels} channels, {format.SamplesPerSecond} Hz, "
                    + $"{format.BitsPerSample}-bit {encoding}";
                if (format.Channels < 4)
                    return $"{description}. Windows exposes the DualSense as {format.Channels} channels. "
                        + "HD haptics needs at least four channels and will stay off to keep the speaker silent.";

                int validBits = extensible ? (ushort)Marshal.ReadInt16(mix, 18) : format.BitsPerSample;
                bool supportedEncoding = (isFloat && format.BitsPerSample == 32 && validBits == 32)
                    || (isPcm && (format.BitsPerSample == 16 || format.BitsPerSample == 24 || format.BitsPerSample == 32)
                        && validBits >= 2 && validBits <= format.BitsPerSample);
                if (format.SamplesPerSecond != HapticsSynth.SampleRate || !supportedEncoding
                    || format.BlockAlign != format.Channels * (format.BitsPerSample / 8))
                    return $"{description}. HD haptics needs a 48 kHz mix format with 32-bit float or signed PCM.";

                if (stop.WaitOne(0)) return null;
                Check(client.Initialize(ShareModeShared, 0, BufferDuration, 0, mix, IntPtr.Zero));
                Marshal.FreeCoTaskMem(mix);
                mix = IntPtr.Zero;
                Check(client.GetBufferSize(out uint bufferFrames));
                var samples = new SampleBuffer(checked((int)bufferFrames), format.Channels,
                    format.BitsPerSample, validBits, isFloat);
                var renderIid = typeof(IAudioRenderClient).GUID;
                Check(client.GetService(ref renderIid, out renderObject));
                var render = (IAudioRenderClient)renderObject;
                Check(render.GetBuffer(bufferFrames, out _));
                Check(render.ReleaseBuffer(bufferFrames, BufferSilent));
                if (stop.WaitOne(0)) return null;
                Check(client.Start());
                started = true;
                lastWarning = null;
                messages.Enqueue((false, description + ". USB HD haptics active on channels 3 and 4."));
                streaming = true;

                while (!stop.WaitOne(5))
                {
                    Check(client.GetCurrentPadding(out uint padding));
                    if (padding >= bufferFrames) continue;
                    uint frames = bufferFrames - padding;
                    samples.Fill(synth, (int)frames);
                    Check(render.GetBuffer(frames, out IntPtr data));
                    bool copied = false;
                    try
                    {
                        samples.CopyTo(data, (int)frames);
                        copied = true;
                    }
                    finally { Check(render.ReleaseBuffer(frames, copied ? 0u : BufferSilent)); }
                }
                return null;
            }
            finally
            {
                streaming = false;
                if (started) client?.Stop();
                if (mix != IntPtr.Zero) Marshal.FreeCoTaskMem(mix);
                Release(renderObject);
                Release(clientObject);
            }
        }

        private static string? ReadFriendlyName(IMMDevice device)
        {
            if (device.OpenPropertyStore(0, out IPropertyStore store) < 0) return null;
            PropVariant value = default;
            try
            {
                var key = FriendlyName;
                return store.GetValue(ref key, out value) >= 0 && value.Type == VtLpwstr
                    ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                PropVariantClear(ref value);
                Release(store);
            }
        }

        private void Warn(string message)
        {
            if (message == lastWarning) return;
            lastWarning = message;
            messages.Enqueue((true, message));
        }

        private static void Check(int result)
        {
            if (result < 0) Marshal.ThrowExceptionForHR(result, new IntPtr(-1));
        }

        private static void Release(object? obj)
        {
            if (obj != null) Marshal.ReleaseComObject(obj);
        }

        // Arrays start at zero. Fill only edits indices 2 and 3 within each frame,
        // so the speaker and any other channels stay silent on every write.
        internal sealed class SampleBuffer
        {
            private readonly int channels;
            private readonly float[]? floats;
            private readonly byte[]? pcm;
            private readonly int width, shift;
            private readonly long fullScale;

            internal SampleBuffer(int frames, int channels, int bits, int validBits, bool isFloat)
            {
                this.channels = channels;
                width = bits / 8;
                shift = bits - validBits;
                fullScale = (1L << (validBits - 1)) - 1;
                if (isFloat) floats = new float[frames * channels];
                else pcm = new byte[frames * channels * width];
            }

            internal void Fill(HapticsSynth synth, int frames)
            {
                synth.BeginBuffer();
                for (int frame = 0; frame < frames; frame++)
                {
                    synth.NextFrame(out float left, out float right);
                    int index = frame * channels + 2;
                    if (floats != null)
                    {
                        floats[index] = left;
                        floats[index + 1] = right;
                    }
                    else
                    {
                        WritePcm(index * width, left);
                        WritePcm((index + 1) * width, right);
                    }
                }
            }

            private void WritePcm(int offset, float sample)
            {
                int value = (int)((long)(sample * (double)fullScale) << shift);
                if (width == 4)
                    BinaryPrimitives.WriteInt32LittleEndian(pcm!.AsSpan(offset, 4), value);
                else if (width == 2)
                    BinaryPrimitives.WriteInt16LittleEndian(pcm!.AsSpan(offset, 2), (short)value);
                else
                {
                    pcm![offset] = (byte)value;
                    pcm[offset + 1] = (byte)(value >> 8);
                    pcm[offset + 2] = (byte)(value >> 16);
                }
            }

            internal void CopyTo(IntPtr destination, int frames)
            {
                if (floats != null) Marshal.Copy(floats, 0, destination, frames * channels);
                else Marshal.Copy(pcm!, 0, destination, frames * channels * width);
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WaveFormat
        {
            internal ushort Tag, Channels;
            internal uint SamplesPerSecond, AverageBytesPerSecond;
            internal ushort BlockAlign, BitsPerSample, ExtraBytes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            internal Guid FormatId;
            internal uint PropertyId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CountedPointer
        {
            internal uint Count;
            internal IntPtr Pointer;
        }

        // PROPVARIANT's pointer union starts at byte 8. The counted-pointer member
        // makes the whole union the correct native size on both x86 and x64.
        [StructLayout(LayoutKind.Explicit)]
        private struct PropVariant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Pointer;
            [FieldOffset(8)] internal CountedPointer CountedValue;
        }

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int CoInitializeEx(IntPtr reserved, uint apartment);
        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void CoUninitialize();
        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IMMDeviceEnumerator instance);
        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int PropVariantClear(ref PropVariant value);

        // IUnknown is implicit. Keep all methods in SDK vtable order, even unused ones.
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, uint states, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr callback);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr callback);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters,
                [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
            [PreserveSig] int GetId(out IntPtr id);
            [PreserveSig] int GetState(out uint state);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, uint flags, long duration, long periodicity, IntPtr format, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr handle);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioRenderClient
        {
            [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
            [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
        }
    }
}
