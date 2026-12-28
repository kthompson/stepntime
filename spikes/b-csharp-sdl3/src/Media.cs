using FFmpeg.AutoGen;

namespace SpikeB;

static unsafe class Media
{
    public static void Init()
    {
        if (OperatingSystem.IsLinux())
            ffmpeg.RootPath = Environment.GetEnvironmentVariable("FFMPEG_ROOT") ?? "/lib/x86_64-linux-gnu";
        else if (Environment.GetEnvironmentVariable("FFMPEG_ROOT") is { } root)
            ffmpeg.RootPath = root;
        DynamicallyLoadedBindings.Initialize();
        ffmpeg.av_log_set_level(ffmpeg.AV_LOG_ERROR);
    }

    public static string Version => ffmpeg.av_version_info();

    static void Check(int ret, string what)
    {
        if (ret < 0)
        {
            var buf = stackalloc byte[256];
            ffmpeg.av_strerror(ret, buf, 256);
            throw new InvalidOperationException($"{what}: {System.Runtime.InteropServices.Marshal.PtrToStringUTF8((IntPtr)buf)}");
        }
    }

    public sealed record DecodedAudio(float[] Pcm, long Frames, int SampleRate, string Codec);

    /// <summary>Decodes a whole file to interleaved stereo float at the given rate.</summary>
    public static DecodedAudio DecodeAudio(string path, int rate = 48000)
    {
        AVFormatContext* fmt = null;
        Check(ffmpeg.avformat_open_input(&fmt, path, null, null), $"open {path}");
        try
        {
            Check(ffmpeg.avformat_find_stream_info(fmt, null), "stream info");
            AVCodec* codec = null;
            int si = ffmpeg.av_find_best_stream(fmt, AVMediaType.AVMEDIA_TYPE_AUDIO, -1, -1, &codec, 0);
            Check(si, "find audio stream");
            var ctx = ffmpeg.avcodec_alloc_context3(codec);
            Check(ffmpeg.avcodec_parameters_to_context(ctx, fmt->streams[si]->codecpar), "codec params");
            Check(ffmpeg.avcodec_open2(ctx, codec, null), "open codec");
            string codecName = ffmpeg.avcodec_get_name(codec->id);

            SwrContext* swr = null;
            AVChannelLayout outLayout;
            ffmpeg.av_channel_layout_default(&outLayout, 2);
            Check(ffmpeg.swr_alloc_set_opts2(&swr, &outLayout, AVSampleFormat.AV_SAMPLE_FMT_FLT, rate,
                &ctx->ch_layout, ctx->sample_fmt, ctx->sample_rate, 0, null), "swr opts");
            Check(ffmpeg.swr_init(swr), "swr init");

            var pcm = new float[rate * 2 * 100];
            long frames = 0;
            var pkt = ffmpeg.av_packet_alloc();
            var frame = ffmpeg.av_frame_alloc();

            static void Convert(SwrContext* swr, AVFrame* f, ref float[] pcm, ref long frames)
            {
                int max = ffmpeg.swr_get_out_samples(swr, f == null ? 0 : f->nb_samples);
                if (max <= 0) return;
                if ((frames + max) * 2 > pcm.Length) Array.Resize(ref pcm, (int)((frames + max) * 2 * 2));
                fixed (float* dst = &pcm[frames * 2])
                {
                    byte* outp = (byte*)dst;
                    int n = f == null
                        ? ffmpeg.swr_convert(swr, &outp, max, null, 0)
                        : ffmpeg.swr_convert(swr, &outp, max, f->extended_data, f->nb_samples);
                    Check(n, "swr convert");
                    frames += n;
                }
            }

            static void Drain(AVCodecContext* ctx, AVFrame* frame, SwrContext* swr, ref float[] pcm, ref long frames)
            {
                while (true)
                {
                    int r = ffmpeg.avcodec_receive_frame(ctx, frame);
                    if (r == ffmpeg.AVERROR(ffmpeg.EAGAIN) || r == ffmpeg.AVERROR_EOF) return;
                    Check(r, "receive frame");
                    Convert(swr, frame, ref pcm, ref frames);
                    ffmpeg.av_frame_unref(frame);
                }
            }

            while (ffmpeg.av_read_frame(fmt, pkt) >= 0)
            {
                if (pkt->stream_index == si)
                {
                    Check(ffmpeg.avcodec_send_packet(ctx, pkt), "send packet");
                    Drain(ctx, frame, swr, ref pcm, ref frames);
                }
                ffmpeg.av_packet_unref(pkt);
            }
            ffmpeg.avcodec_send_packet(ctx, null);
            Drain(ctx, frame, swr, ref pcm, ref frames);
            Convert(swr, null, ref pcm, ref frames);

            ffmpeg.av_frame_free(&frame);
            ffmpeg.av_packet_free(&pkt);
            ffmpeg.swr_free(&swr);
            ffmpeg.avcodec_free_context(&ctx);
            return new DecodedAudio(pcm, frames, rate, codecName);
        }
        finally
        {
            ffmpeg.avformat_close_input(&fmt);
        }
    }
}

/// <summary>Sequential video decoder: holds the frame on screen and the next one.</summary>
sealed unsafe class VideoDecoder : IDisposable
{
    AVFormatContext* _fmt;
    AVCodecContext* _ctx;
    AVPacket* _pkt;
    AVFrame* _next;
    readonly int _stream;
    readonly double _timeBase;
    bool _eof;

    public int Width { get; }
    public int Height { get; }
    public double Fps { get; }
    public AVFrame* Next => _next;
    public double NextPts { get; private set; } = double.NaN;

    public VideoDecoder(string path)
    {
        AVFormatContext* fmt = null;
        if (ffmpeg.avformat_open_input(&fmt, path, null, null) < 0) throw new IOException($"open {path}");
        _fmt = fmt;
        ffmpeg.avformat_find_stream_info(_fmt, null);
        AVCodec* codec = null;
        _stream = ffmpeg.av_find_best_stream(_fmt, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, &codec, 0);
        if (_stream < 0) throw new IOException("no video stream");
        var st = _fmt->streams[_stream];
        _ctx = ffmpeg.avcodec_alloc_context3(codec);
        ffmpeg.avcodec_parameters_to_context(_ctx, st->codecpar);
        _ctx->thread_count = 2;
        if (ffmpeg.avcodec_open2(_ctx, codec, null) < 0) throw new IOException("open video codec");
        _timeBase = ffmpeg.av_q2d(st->time_base);
        Fps = ffmpeg.av_q2d(st->avg_frame_rate);
        Width = _ctx->width;
        Height = _ctx->height;
        _pkt = ffmpeg.av_packet_alloc();
        _next = ffmpeg.av_frame_alloc();
        Advance();
    }

    /// <summary>Decodes the next frame into <see cref="Next"/>. Returns false at end of stream.</summary>
    public bool Advance()
    {
        while (true)
        {
            ffmpeg.av_frame_unref(_next);
            int r = ffmpeg.avcodec_receive_frame(_ctx, _next);
            if (r == 0)
            {
                long ts = _next->best_effort_timestamp;
                NextPts = ts * _timeBase;
                return true;
            }
            if (r == ffmpeg.AVERROR_EOF) { NextPts = double.PositiveInfinity; return false; }
            if (_eof) { ffmpeg.avcodec_send_packet(_ctx, null); continue; }
            while (true)
            {
                if (ffmpeg.av_read_frame(_fmt, _pkt) < 0) { _eof = true; ffmpeg.avcodec_send_packet(_ctx, null); break; }
                bool mine = _pkt->stream_index == _stream;
                if (mine) ffmpeg.avcodec_send_packet(_ctx, _pkt);
                ffmpeg.av_packet_unref(_pkt);
                if (mine) break;
            }
        }
    }

    public void Dispose()
    {
        var f = _next; ffmpeg.av_frame_free(&f);
        var p = _pkt; ffmpeg.av_packet_free(&p);
        var c = _ctx; ffmpeg.avcodec_free_context(&c);
        var fm = _fmt; ffmpeg.avformat_close_input(&fm);
    }
}
