//! FFmpeg decoding through ffmpeg-next: whole-file audio to 48 kHz stereo f32, and a streaming
//! video decoder that keeps the next frame ready.

use ff::{ChannelLayout, format::Sample, format::sample::Type as SampleType, media::Type, software::resampling};
use ffmpeg_next as ff;

pub struct DecodedAudio {
    pub pcm: Vec<f32>,
    pub frames: usize,
    pub sample_rate: u32,
    pub codec: String,
}

pub fn init() {
    ff::init().expect("ffmpeg init");
    ff::util::log::set_level(ff::util::log::Level::Error);
}

pub fn version() -> String {
    unsafe { std::ffi::CStr::from_ptr(ff::ffi::av_version_info()) }.to_string_lossy().into_owned()
}

pub fn decode_audio(path: &str, rate: u32) -> Result<DecodedAudio, ff::Error> {
    let mut input = ff::format::input(path)?;
    let stream = input.streams().best(Type::Audio).ok_or(ff::Error::StreamNotFound)?;
    let index = stream.index();
    let ctx = ff::codec::context::Context::from_parameters(stream.parameters())?;
    let mut decoder = ctx.decoder().audio()?;
    let codec = decoder.codec().map(|c| c.name().to_string()).unwrap_or_default();
    let mut layout = decoder.channel_layout();
    if layout.is_empty() {
        layout = ChannelLayout::default(decoder.channels() as i32);
    }
    let mut swr =
        resampling::Context::get(decoder.format(), layout, decoder.rate(), Sample::F32(SampleType::Packed), ChannelLayout::STEREO, rate)?;
    let mut pcm = Vec::with_capacity(rate as usize * 2 * 100);
    let mut frame = ff::frame::Audio::empty();
    for (s, packet) in input.packets() {
        if s.index() == index {
            decoder.send_packet(&packet)?;
            drain(&mut decoder, &mut swr, &mut frame, layout, &mut pcm)?;
        }
    }
    decoder.send_eof()?;
    drain(&mut decoder, &mut swr, &mut frame, layout, &mut pcm)?;
    while swr.delay().is_some() {
        let mut tail = ff::frame::Audio::new(Sample::F32(SampleType::Packed), 4096, ChannelLayout::STEREO);
        swr.flush(&mut tail)?;
        if tail.samples() == 0 {
            break;
        }
        append(&tail, &mut pcm);
    }
    let frames = pcm.len() / 2;
    Ok(DecodedAudio { pcm, frames, sample_rate: rate, codec })
}

fn append(out: &ff::frame::Audio, pcm: &mut Vec<f32>) {
    let n = out.samples() * 2;
    pcm.extend_from_slice(bytemuck::cast_slice(&out.data(0)[..n * 4]));
}

fn drain(
    decoder: &mut ff::decoder::Audio,
    swr: &mut resampling::Context,
    frame: &mut ff::frame::Audio,
    layout: ChannelLayout,
    pcm: &mut Vec<f32>,
) -> Result<(), ff::Error> {
    while decoder.receive_frame(frame).is_ok() {
        if frame.channel_layout().is_empty() {
            frame.set_channel_layout(layout);
        }
        let mut out = ff::frame::Audio::empty();
        swr.run(frame, &mut out)?;
        append(&out, pcm);
    }
    Ok(())
}

pub struct VideoDecoder {
    input: ff::format::context::Input,
    decoder: ff::decoder::Video,
    stream: usize,
    time_base: f64,
    pub fps: f64,
    pub next: ff::frame::Video,
    pub next_pts: f64,
    packet: ff::Packet,
    eof: bool,
}

impl VideoDecoder {
    pub fn open(path: &str) -> Result<VideoDecoder, ff::Error> {
        let input = ff::format::input(path)?;
        let st = input.streams().best(Type::Video).ok_or(ff::Error::StreamNotFound)?;
        let stream = st.index();
        let time_base = f64::from(st.time_base());
        let fps = f64::from(st.avg_frame_rate());
        let mut ctx = ff::codec::context::Context::from_parameters(st.parameters())?;
        ctx.set_threading(ff::threading::Config { kind: ff::threading::Type::Frame, count: 4 });
        let decoder = ctx.decoder().video()?;
        let mut v = VideoDecoder {
            input,
            decoder,
            stream,
            time_base,
            fps,
            next: ff::frame::Video::empty(),
            next_pts: f64::INFINITY,
            packet: ff::Packet::empty(),
            eof: false,
        };
        v.advance();
        Ok(v)
    }

    /// Decodes the following frame into `next`. Returns false at the end of the stream.
    pub fn advance(&mut self) -> bool {
        loop {
            if self.decoder.receive_frame(&mut self.next).is_ok() {
                let ts = self.next.timestamp().or(self.next.pts()).unwrap_or(0);
                self.next_pts = ts as f64 * self.time_base;
                return true;
            }
            if self.eof {
                self.next_pts = f64::INFINITY;
                return false;
            }
            match self.packet.read(&mut self.input) {
                Ok(()) => {
                    if self.packet.stream() == self.stream {
                        let _ = self.decoder.send_packet(&self.packet);
                    }
                }
                Err(ff::Error::Eof) => {
                    self.eof = true;
                    let _ = self.decoder.send_eof();
                }
                Err(_) => {}
            }
        }
    }
}
