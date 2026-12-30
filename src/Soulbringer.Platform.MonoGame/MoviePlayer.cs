// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;

namespace Soulbringer.Platform.MonoGame
{
    // NF-034 Plays the original's one movie, data/intro.bik (Bink 1 "BIKh", 320x240, 25 fps, Bink audio 44.1 kHz
    // stereo, 1:38). The original plays it through BINKW32.DLL (video_bink_play_intro 0x58b1a0: BinkOpen
    // "intro.bik", BinkDoFrame / BinkCopyToBuffer onto the primary surface each BinkWait, any key ends it) before the
    // frontend. There is no managed Bink decoder, so the rebuild uses FFmpeg (its binkvideo / binkaudio_rdft decoders)
    // as an optional runtime dependency: `ffmpeg` on PATH or SB_FFMPEG. Not found = the Opening Cinematic button explains that.
    // Two ffmpeg processes: the audio, decoded whole to 16-bit PCM first (about 17 MB), and the video as raw RGBA
    // frames streamed through a small queue; the frame shown follows the clock started with the sound.
    public class MoviePlayer : IDisposable
    {
        public const string FfmpegVariable = "SB_FFMPEG";
        public const int SampleRate = 44100;
        const int QueueFrames = 12;

        public int Width, Height;
        public double Fps = 25;
        public bool Done;
        public int FramesShown;
        public string Error;

        GraphicsDevice device;
        Texture2D texture;
        Process video, audio;
        Thread videoThread, audioThread;
        readonly Queue<byte[]> frames = new Queue<byte[]>();
        readonly object gate = new object();
        bool videoEnded;
        byte[] pcm;
        bool audioReady;
        SoundEffect sound;
        SoundEffectInstance voice;
        // The frame clock: real time from the moment the sound starts (MonoGame's update time is capped after a
        // stall, which would leave the picture behind the sound for good).
        readonly Stopwatch clock = new Stopwatch();
        bool started;
        double waited;
        float volume;
        volatile bool stopping;

        // ffmpeg's full path, or null.
        public static string FindFfmpeg()
        {
            string env = Environment.GetEnvironmentVariable(FfmpegVariable);
            if (!string.IsNullOrEmpty(env))
                return File.Exists(env) ? env : null;
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] names = OperatingSystem.IsWindows() ? new[] { "ffmpeg.exe" } : new[] { "ffmpeg" };
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                if (dir.Length == 0)
                    continue;
                foreach (string n in names)
                {
                    string p = Path.Combine(dir, n);
                    if (File.Exists(p))
                        return p;
                }
            }
            return null;
        }

        // Why the movie cannot be played (null = it can).
        public static string Unavailable(string moviePath, string ffmpeg)
        {
            if (moviePath == null || !File.Exists(moviePath))
                return "The game files have no intro movie (data/intro.bik).";
            if (ffmpeg == null)
                return "Playing the intro movie needs FFmpeg (install ffmpeg or set SB_FFMPEG).";
            int w, h;
            double fps;
            if (!ReadBinkHeader(moviePath, out w, out h, out fps))
                return "data/intro.bik is not a Bink movie.";
            return null;
        }

        // The Bink 1 header: "BIK" + version, frame count at 8, width 0x14, height 0x18, fps 0x1c / 0x20.
        public static bool ReadBinkHeader(string path, out int width, out int height, out double fps)
        {
            width = height = 0;
            fps = 25;
            try
            {
                byte[] h = new byte[0x2c];
                using (FileStream f = File.OpenRead(path))
                {
                    if (f.Read(h, 0, h.Length) != h.Length)
                        return false;
                }
                if (h[0] != 'B' || h[1] != 'I' || h[2] != 'K')
                    return false;
                width = BitConverter.ToInt32(h, 0x14);
                height = BitConverter.ToInt32(h, 0x18);
                int num = BitConverter.ToInt32(h, 0x1c), den = BitConverter.ToInt32(h, 0x20);
                if (num > 0 && den > 0)
                    fps = (double)num / den;
                return width > 0 && height > 0 && width <= 4096 && height <= 4096;
            }
            catch (IOException)
            {
                return false;
            }
        }

        public MoviePlayer(GraphicsDevice device, string path, string ffmpeg, float volume)
        {
            this.device = device;
            this.volume = volume;
            if (!ReadBinkHeader(path, out Width, out Height, out Fps))
            {
                Error = "not a Bink movie";
                Done = true;
                return;
            }
            texture = new Texture2D(device, Width, Height, false, SurfaceFormat.Color);
            try
            {
                video = Start(ffmpeg, "-v", "error", "-nostdin", "-i", path, "-an", "-f", "rawvideo", "-pix_fmt", "rgba", "-");
                audio = Start(ffmpeg, "-v", "error", "-nostdin", "-i", path, "-vn", "-f", "s16le", "-acodec", "pcm_s16le",
                    "-ac", "2", "-ar", SampleRate.ToString(System.Globalization.CultureInfo.InvariantCulture), "-");
            }
            catch (Exception e)
            {
                Error = e.Message;
                Done = true;
                return;
            }
            // The streams are taken here, on the caller's thread: the workers never touch the Process fields, which
            // Dispose clears.
            Stream videoOut = video.StandardOutput.BaseStream, audioOut = audio.StandardOutput.BaseStream;
            videoThread = new Thread(() => ReadVideo(videoOut)) { IsBackground = true, Name = "movie video" };
            audioThread = new Thread(() => ReadAudio(audioOut)) { IsBackground = true, Name = "movie audio" };
            videoThread.Start();
            audioThread.Start();
        }

        static Process Start(string ffmpeg, params string[] args)
        {
            ProcessStartInfo si = new ProcessStartInfo(ffmpeg);
            foreach (string a in args)
                si.ArgumentList.Add(a);
            si.RedirectStandardOutput = true;
            si.RedirectStandardError = true;
            si.UseShellExecute = false;
            si.CreateNoWindow = true;
            Process p = Process.Start(si);
            p.ErrorDataReceived += (s, e) => { };
            p.BeginErrorReadLine();
            return p;
        }

        void ReadVideo(Stream s)
        {
            int size = Width * Height * 4;
            try
            {
                while (!stopping)
                {
                    byte[] f = new byte[size];
                    int got = 0;
                    while (got < size)
                    {
                        int n = s.Read(f, got, size - got);
                        if (n <= 0)
                            break;
                        got += n;
                    }
                    if (got < size)
                        break;
                    lock (gate)
                    {
                        while (frames.Count >= QueueFrames && !stopping)
                            Monitor.Wait(gate, 100);
                        frames.Enqueue(f);
                    }
                }
            }
            catch (Exception)
            {
            }
            lock (gate)
                videoEnded = true;
        }

        void ReadAudio(Stream s)
        {
            try
            {
                MemoryStream m = new MemoryStream();
                s.CopyTo(m);
                byte[] b = m.ToArray();
                lock (gate)
                {
                    pcm = b.Length >= 4 ? b : null;
                    audioReady = true;
                }
            }
            catch (Exception)
            {
                lock (gate)
                    audioReady = true;
            }
        }

        public void Skip()
        {
            Done = true;
        }

        public void Update(float dt)
        {
            if (Done)
                return;
            if (!started)
            {
                // Wait for the sound (at most 3 s; then the movie runs silent).
                bool ready;
                byte[] samples;
                lock (gate)
                {
                    ready = audioReady;
                    samples = pcm;
                }
                waited += dt;
                if (!ready && waited < 3.0)
                    return;
                if (samples != null)
                {
                    try
                    {
                        int len = samples.Length - samples.Length % 4;
                        sound = new SoundEffect(samples, 0, len, SampleRate, AudioChannels.Stereo, 0, 0);
                        voice = sound.CreateInstance();
                        voice.Volume = MathHelper.Clamp(volume, 0, 1);
                        voice.Play();
                    }
                    catch (Exception)
                    {
                        voice = null;   // no audio device: the picture alone
                    }
                }
                started = true;
                clock.Restart();
            }
            int want = (int)(clock.Elapsed.TotalSeconds * Fps);
            byte[] show = null;
            bool ended;
            lock (gate)
            {
                while (FramesShown <= want && frames.Count > 0)
                {
                    show = frames.Dequeue();
                    FramesShown++;
                }
                Monitor.PulseAll(gate);
                ended = videoEnded && frames.Count == 0;
            }
            if (show != null)
                texture.SetData(show);
            if (ended && FramesShown <= want)
                Done = true;
        }

        // The frame scaled to fit the screen, aspect kept, on black.
        public void Draw(SpriteBatch batch, int width, int height)
        {
            device.Clear(Color.Black);
            if (texture == null || FramesShown == 0)
                return;
            float scale = Math.Min((float)width / Width, (float)height / Height);
            int w = (int)(Width * scale), h = (int)(Height * scale);
            batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp);
            batch.Draw(texture, new Rectangle((width - w) / 2, (height - h) / 2, w, h), Color.White);
            batch.End();
        }

        public void Dispose()
        {
            stopping = true;
            clock.Stop();
            lock (gate)
                Monitor.PulseAll(gate);
            // Kill first (unblocks the workers' reads), then join them, then reap the processes.
            foreach (Process p in new[] { video, audio })
            {
                if (p == null)
                    continue;
                try
                {
                    if (!p.HasExited)
                        p.Kill(true);
                }
                catch (Exception)
                {
                }
            }
            foreach (Thread t in new[] { videoThread, audioThread })
            {
                if (t != null && t.IsAlive)
                    t.Join(2000);
            }
            foreach (Process p in new[] { video, audio })
            {
                if (p == null)
                    continue;
                try
                {
                    p.WaitForExit(2000);
                }
                catch (Exception)
                {
                }
                p.Dispose();
            }
            video = audio = null;
            videoThread = audioThread = null;
            if (voice != null)
            {
                voice.Stop();
                voice.Dispose();
                voice = null;
            }
            if (sound != null)
            {
                sound.Dispose();
                sound = null;
            }
            if (texture != null)
            {
                texture.Dispose();
                texture = null;
            }
        }
    }
}
