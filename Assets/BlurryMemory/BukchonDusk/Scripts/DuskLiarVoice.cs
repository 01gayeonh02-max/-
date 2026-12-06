using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// Push-to-talk voice over the existing NGO connection: microphone -> 16 kHz mono -> IMA ADPCM (4 bit) ->
    /// unreliable named message -> host checks whose turn it is -> relay -> jitter buffer -> AudioSource.
    /// Nothing is written to disk. Without a microphone the player still hears everyone and plays normally.
    /// </summary>
    public sealed class DuskLiarVoice : MonoBehaviour
    {
        public const int Rate = 16000;
        public const int FrameSamples = 640;            // 40 ms
        const int FrameBytes = FrameSamples / 2;
        const int HeaderBytes = 5;                      // sequence (2) + predictor (2) + step index (1)

        [Tooltip("Set by the HUD while V is held.")]
        public bool PushToTalk;
        [Tooltip("Verification only: holding V sends a quiet synthetic 440 Hz tone through the same send/relay/play path and the microphone is never opened, whether one exists or not. Switched on by -duskVoiceTone in the editor and in development builds.")]
        public bool useTestTone;
        public bool IsSendingTone => IsCapturing && toneMode;
        [Range(0f, 2f)] public float playbackVolume = 1f;

        public bool HasMicrophone { get; private set; }
        public bool IsCapturing { get; private set; }
        public float InputLevel { get; private set; }
        public int FramesSent { get; private set; }
        public int FramesReceived { get; private set; }
        /// <summary>Host only: frames passed on, and frames refused because the sender had no turn.</summary>
        public int FramesRelayed { get; private set; }
        public int FramesRefused { get; private set; }

        public bool IsSeatSpeaking(int seat) =>
            seat >= 0 && seat < DuskLiarGame.SeatCount && Time.realtimeSinceStartup - lastHeard[seat] < 0.35f;

        DuskLiarGame game;
        string device;
        AudioClip micClip;
        int micRead, micRate, micChannels;
        bool toneMode;
        float toneClock;
        double tonePhase;
        float[] micChunk;
        readonly float[] frame = new float[FrameSamples];
        readonly byte[] packet = new byte[HeaderBytes + FrameBytes];
        readonly byte[] relay = new byte[HeaderBytes + FrameBytes];
        ushort sequence;
        int encPredictor, encIndex;
        readonly float[] lastHeard = new float[DuskLiarGame.SeatCount];
        readonly Line[] lines = new Line[DuskLiarGame.SeatCount];
        readonly float[] decoded = new float[FrameSamples];
        readonly int[] windowCount = new int[DuskLiarGame.SeatCount];
        readonly float[] windowStart = new float[DuskLiarGame.SeatCount];
        float deviceCheck;

        void Awake()
        {
            game = GetComponent<DuskLiarGame>();
            for (int i = 0; i < lastHeard.Length; i++) lastHeard[i] = -10f;
            foreach (var arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, "-duskVoiceTone", StringComparison.OrdinalIgnoreCase) && (Application.isEditor || Debug.isDebugBuild)) useTestTone = true;
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= deviceCheck)
            {
                deviceCheck = Time.realtimeSinceStartup + 2f;
                try { HasMicrophone = Microphone.devices.Length > 0; }
                catch (Exception) { HasMicrophone = false; }
            }
            bool want = PushToTalk && game != null && game.LocalCanTalk;
            if (want && !IsCapturing) Begin();
            else if (!want && IsCapturing) End();
            if (!IsCapturing) { InputLevel = 0f; return; }
            if (toneMode) PumpTone();
            else PumpMicrophone();
        }

        void OnDisable() => End();

        void OnDestroy()
        {
            foreach (var line in lines)
                if (line != null && line.clip != null) Destroy(line.clip);
        }

        void Begin()
        {
            encPredictor = 0;
            encIndex = 0;
            toneMode = false;
            if (useTestTone)            // decided before any microphone call, so no real audio is ever captured
            {
                toneMode = true;
                toneClock = 0f;
                IsCapturing = true;
                return;
            }
            if (HasMicrophone)
            {
                try
                {
                    device = Microphone.devices[0];
                    micClip = Microphone.Start(device, true, 1, Rate);
                }
                catch (Exception) { micClip = null; }
                if (micClip != null)
                {
                    micRate = micClip.frequency;
                    micChannels = Mathf.Max(1, micClip.channels);
                    micRead = 0;
                    int chunk = Mathf.Max(1, Mathf.RoundToInt(FrameSamples * (micRate / (float)Rate)));
                    if (micChunk == null || micChunk.Length != chunk * micChannels) micChunk = new float[chunk * micChannels];
                    IsCapturing = true;
                }
            }
        }

        void End()
        {
            if (micClip != null)
            {
                try { Microphone.End(device); }
                catch (Exception) { }
                Destroy(micClip);
                micClip = null;
            }
            IsCapturing = false;
            toneMode = false;
        }

        void PumpMicrophone()
        {
            int position;
            try { position = Microphone.GetPosition(device); }
            catch (Exception) { End(); return; }
            int total = micClip.samples;
            int chunk = micChunk.Length / micChannels;
            if (position < 0 || total <= 0) return;
            int available = (position - micRead + total) % total;
            int guard = 0;
            while (available >= chunk && guard++ < 8)
            {
                micClip.GetData(micChunk, micRead);         // wraps round the one-second loop by itself
                micRead = (micRead + chunk) % total;
                available -= chunk;
                for (int i = 0; i < FrameSamples; i++)       // nearest-lower resample; a no-op at 16 kHz
                {
                    float at = i * (chunk - 1) / (float)(FrameSamples - 1);
                    int a = Mathf.Min((int)at, chunk - 1), b = Mathf.Min(a + 1, chunk - 1);
                    frame[i] = Mathf.Lerp(micChunk[a * micChannels], micChunk[b * micChannels], at - a);
                }
                SendFrame();
            }
        }

        void PumpTone()
        {
            toneClock += Time.unscaledDeltaTime;
            const float span = FrameSamples / (float)Rate;
            int guard = 0;
            while (toneClock >= span && guard++ < 4)
            {
                toneClock -= span;
                for (int i = 0; i < FrameSamples; i++)
                {
                    frame[i] = (float)Math.Sin(tonePhase) * 0.12f;
                    tonePhase += 2.0 * Math.PI * 440.0 / Rate;
                }
                if (tonePhase > 2.0 * Math.PI * 1000.0) tonePhase = 0;
                SendFrame();
            }
        }

        void SendFrame()
        {
            float peak = 0f;
            for (int i = 0; i < FrameSamples; i++) peak = Mathf.Max(peak, Mathf.Abs(frame[i]));
            InputLevel = Mathf.Lerp(InputLevel, peak, 0.5f);
            sequence++;
            packet[0] = (byte)sequence;
            packet[1] = (byte)(sequence >> 8);
            packet[2] = (byte)encPredictor;
            packet[3] = (byte)(encPredictor >> 8);
            packet[4] = (byte)encIndex;
            for (int i = 0; i < FrameBytes; i++)
            {
                int low = Encode(frame[i * 2]);
                int high = Encode(frame[i * 2 + 1]);
                packet[HeaderBytes + i] = (byte)(low | (high << 4));
            }
            var writer = new FastBufferWriter(packet.Length, Allocator.Temp);
            try
            {
                writer.WriteBytesSafe(packet, packet.Length);
                if (game.ToServer(DuskLiarGame.MsgVoiceUp, writer, NetworkDelivery.Unreliable)) FramesSent++;
            }
            finally { writer.Dispose(); }
        }

        // ------------------------------------------------------------------ host: turn check and relay
        internal void ServerReceive(ulong sender, FastBufferReader reader)
        {
            int seat = game.ServerSeatOf(sender);
            if (seat < 0 || reader.Length - reader.Position != relay.Length || !game.ServerTalkAllowed(seat)) { FramesRefused++; return; }
            float now = Time.realtimeSinceStartup;
            if (now - windowStart[seat] > 1f) { windowStart[seat] = now; windowCount[seat] = 0; }
            if (++windowCount[seat] > 40) { FramesRefused++; return; }      // 25 frames a second is the honest rate
            var buffer = relay;
            reader.ReadBytesSafe(ref buffer, buffer.Length);
            var writer = new FastBufferWriter(relay.Length + 1, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)seat);
                writer.WriteBytesSafe(relay, relay.Length);
                for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                {
                    ulong client = game.ServerClientAt(i);
                    if (client == DuskLiarGame.NoClient || client == sender) continue;
                    game.ToClient(client, DuskLiarGame.MsgVoiceDown, writer, NetworkDelivery.Unreliable);
                }
                FramesRelayed++;
            }
            finally { writer.Dispose(); }
        }

        // ------------------------------------------------------------------ everyone: decode and play
        internal void ClientReceive(FastBufferReader reader)
        {
            if (reader.Length - reader.Position != relay.Length + 1) return;
            reader.ReadValueSafe(out byte seat);
            if (seat >= DuskLiarGame.SeatCount) return;
            var data = received;
            reader.ReadBytesSafe(ref data, data.Length);
            int predictor = (short)(data[2] | (data[3] << 8));
            int index = Mathf.Clamp(data[4], 0, 88);
            for (int i = 0; i < FrameBytes; i++)
            {
                int b = data[HeaderBytes + i];
                decoded[i * 2] = Decode(b & 15, ref predictor, ref index);
                decoded[i * 2 + 1] = Decode(b >> 4, ref predictor, ref index);
            }
            if (lines[seat] == null) lines[seat] = MakeLine(seat);
            lines[seat].source.volume = playbackVolume;
            lines[seat].Push(decoded, FrameSamples);
            lastHeard[seat] = Time.realtimeSinceStartup;
            FramesReceived++;
        }

        readonly byte[] received = new byte[HeaderBytes + FrameBytes];

        Line MakeLine(int seat)
        {
            var line = new Line();
            var holder = new GameObject("Dusk Voice " + (seat + 1));
            holder.transform.SetParent(transform, false);
            line.source = holder.AddComponent<AudioSource>();
            line.clip = AudioClip.Create("Dusk Voice " + (seat + 1), Rate, 1, Rate, true, line.Read);
            line.source.clip = line.clip;
            line.source.loop = true;
            line.source.spatialBlend = 0f;
            line.source.playOnAwake = false;
            line.source.Play();
            return line;
        }

        sealed class Line
        {
            public AudioSource source;
            public AudioClip clip;
            readonly float[] ring = new float[Rate * 2];
            readonly object gate = new();
            int read, write, count;
            bool primed;

            public void Push(float[] samples, int n)
            {
                lock (gate)
                {
                    for (int i = 0; i < n; i++)
                    {
                        if (count == ring.Length) { read = (read + 1) % ring.Length; count--; }
                        ring[write] = samples[i];
                        write = (write + 1) % ring.Length;
                        count++;
                    }
                }
            }

            public void Read(float[] data)          // audio thread
            {
                lock (gate)
                {
                    if (!primed && count >= Rate / 10) primed = true;       // 100 ms of cushion against jitter
                    for (int i = 0; i < data.Length; i++)
                    {
                        if (primed && count > 0)
                        {
                            data[i] = ring[read];
                            read = (read + 1) % ring.Length;
                            count--;
                        }
                        else data[i] = 0f;
                    }
                    if (count == 0) primed = false;
                }
            }
        }

        // ------------------------------------------------------------------ IMA ADPCM
        static readonly int[] IndexTable = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };
        static readonly int[] StepTable =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
            130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060,
            1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484,
            7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
        };

        int Encode(float value)
        {
            int sample = Mathf.Clamp(Mathf.RoundToInt(value * 32767f), -32768, 32767);
            int diff = sample - encPredictor;
            int code = 0;
            if (diff < 0) { code = 8; diff = -diff; }
            int step = StepTable[encIndex];
            int delta = step >> 3;
            if (diff >= step) { code |= 4; diff -= step; delta += step; }
            step >>= 1;
            if (diff >= step) { code |= 2; diff -= step; delta += step; }
            step >>= 1;
            if (diff >= step) { code |= 1; delta += step; }
            encPredictor = Mathf.Clamp((code & 8) != 0 ? encPredictor - delta : encPredictor + delta, -32768, 32767);
            encIndex = Mathf.Clamp(encIndex + IndexTable[code], 0, 88);
            return code;
        }

        static float Decode(int code, ref int predictor, ref int index)
        {
            int step = StepTable[index];
            int delta = step >> 3;
            if ((code & 4) != 0) delta += step;
            if ((code & 2) != 0) delta += step >> 1;
            if ((code & 1) != 0) delta += step >> 2;
            predictor = Mathf.Clamp((code & 8) != 0 ? predictor - delta : predictor + delta, -32768, 32767);
            index = Mathf.Clamp(index + IndexTable[code], 0, 88);
            return predictor / 32768f;
        }
    }
}
