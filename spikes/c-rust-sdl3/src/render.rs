//! wgpu renderer: a YUV video background (three R8 planes, converted in the shader) and
//! instanced solid rectangles for the receptors and notes.

use bytemuck::{Pod, Zeroable};

pub const WIDTH: u32 = 1280;
pub const HEIGHT: u32 = 720;
const MAX_RECTS: usize = 256;

const SHADER: &str = r#"
struct VsOut { @builtin(position) pos: vec4<f32>, @location(0) uv: vec2<f32> };

@vertex fn vs_video(@builtin(vertex_index) i: u32) -> VsOut {
    let p = vec2<f32>(f32((i << 1u) & 2u), f32(i & 2u));
    var o: VsOut;
    o.pos = vec4<f32>(p * 2.0 - 1.0, 0.0, 1.0);
    o.uv = vec2<f32>(p.x, 1.0 - p.y);
    return o;
}

@group(0) @binding(0) var ty: texture_2d<f32>;
@group(0) @binding(1) var tu: texture_2d<f32>;
@group(0) @binding(2) var tv: texture_2d<f32>;
@group(0) @binding(3) var smp: sampler;

@fragment fn fs_video(in: VsOut) -> @location(0) vec4<f32> {
    let y = (textureSample(ty, smp, in.uv).r - 16.0 / 255.0) * (255.0 / 219.0);
    let u = (textureSample(tu, smp, in.uv).r - 128.0 / 255.0) * (255.0 / 224.0);
    let v = (textureSample(tv, smp, in.uv).r - 128.0 / 255.0) * (255.0 / 224.0);
    return vec4<f32>(y + 1.402 * v, y - 0.344136 * u - 0.714136 * v, y + 1.772 * u, 1.0);
}

struct RectOut { @builtin(position) pos: vec4<f32>, @location(0) color: vec4<f32> };

@vertex fn vs_rect(@builtin(vertex_index) i: u32, @location(0) rect: vec4<f32>, @location(1) color: vec4<f32>) -> RectOut {
    var corners = array<vec2<f32>, 6>(vec2(0.0, 0.0), vec2(1.0, 0.0), vec2(0.0, 1.0), vec2(1.0, 0.0), vec2(1.0, 1.0), vec2(0.0, 1.0));
    let px = rect.xy + corners[i] * rect.zw;
    var o: RectOut;
    o.pos = vec4<f32>(px.x / 640.0 - 1.0, 1.0 - px.y / 360.0, 0.0, 1.0);
    o.color = color;
    return o;
}

@fragment fn fs_rect(in: RectOut) -> @location(0) vec4<f32> { return in.color; }
"#;

#[repr(C)]
#[derive(Clone, Copy, Pod, Zeroable)]
pub struct Rect {
    pub xywh: [f32; 4],
    pub color: [f32; 4],
}

pub struct Renderer {
    surface: wgpu::Surface<'static>,
    device: wgpu::Device,
    queue: wgpu::Queue,
    video_pipeline: wgpu::RenderPipeline,
    rect_pipeline: wgpu::RenderPipeline,
    planes: [wgpu::Texture; 3],
    video_bind: wgpu::BindGroup,
    rects: wgpu::Buffer,
    pub rect_list: Vec<Rect>,
    pub adapter_info: wgpu::AdapterInfo,
    pub present_mode: wgpu::PresentMode,
    /// Host time (ms) the last `draw` spent acquiring, encoding + submitting, and presenting.
    pub last_split: [f64; 3],
}

impl Renderer {
    /// # Safety
    /// `window` must outlive the renderer.
    pub unsafe fn new(window: &sdl3::video::Window) -> Result<Renderer, String> {
        let instance = wgpu::Instance::new(wgpu::InstanceDescriptor::new_without_display_handle_from_env());
        let target = unsafe { wgpu::SurfaceTargetUnsafe::from_display_and_window(window, window) }.map_err(|e| e.to_string())?;
        let surface = unsafe { instance.create_surface_unsafe(target) }.map_err(|e| e.to_string())?;
        let adapter = pollster::block_on(
            instance.request_adapter(&wgpu::RequestAdapterOptions { compatible_surface: Some(&surface), ..Default::default() }),
        )
        .map_err(|e| e.to_string())?;
        let adapter_info = adapter.get_info();
        let (device, queue) = pollster::block_on(adapter.request_device(&wgpu::DeviceDescriptor::default())).map_err(|e| e.to_string())?;

        let caps = surface.get_capabilities(&adapter);
        let format = caps.formats.iter().copied().find(|f| !f.has_srgb_suffix()).unwrap_or(caps.formats[0]);
        // Xvfb has no vsync; the frame limiter paces. Mailbox presents on the WSI thread, while
        // Immediate blocks in XPutImage under Xvfb (up to 25 ms per present with lavapipe).
        let wanted = match std::env::var("SPIKE_PRESENT_MODE").as_deref() {
            Ok("fifo") => vec![wgpu::PresentMode::Fifo],
            Ok("mailbox") => vec![wgpu::PresentMode::Mailbox],
            Ok("immediate") => vec![wgpu::PresentMode::Immediate],
            _ => vec![wgpu::PresentMode::Mailbox, wgpu::PresentMode::Immediate],
        };
        let present_mode = wanted.into_iter().find(|m| caps.present_modes.contains(m)).unwrap_or(wgpu::PresentMode::Fifo);
        surface.configure(
            &device,
            &wgpu::SurfaceConfiguration {
                usage: wgpu::TextureUsages::RENDER_ATTACHMENT,
                format,
                width: WIDTH,
                height: HEIGHT,
                present_mode,
                desired_maximum_frame_latency: std::env::var("SPIKE_FRAME_LATENCY").ok().and_then(|v| v.parse().ok()).unwrap_or(2),
                alpha_mode: caps.alpha_modes[0],
                view_formats: vec![],
                color_space: Default::default(),
            },
        );

        let shader = device
            .create_shader_module(wgpu::ShaderModuleDescriptor { label: Some("spike"), source: wgpu::ShaderSource::Wgsl(SHADER.into()) });
        let plane = |w, h| {
            device.create_texture(&wgpu::TextureDescriptor {
                label: None,
                size: wgpu::Extent3d { width: w, height: h, depth_or_array_layers: 1 },
                mip_level_count: 1,
                sample_count: 1,
                dimension: wgpu::TextureDimension::D2,
                format: wgpu::TextureFormat::R8Unorm,
                usage: wgpu::TextureUsages::TEXTURE_BINDING | wgpu::TextureUsages::COPY_DST,
                view_formats: &[],
                texture_binding_view_dimension: None,
            })
        };
        let planes = [plane(WIDTH, HEIGHT), plane(WIDTH / 2, HEIGHT / 2), plane(WIDTH / 2, HEIGHT / 2)];
        let tex_entry = |binding| wgpu::BindGroupLayoutEntry {
            binding,
            visibility: wgpu::ShaderStages::FRAGMENT,
            ty: wgpu::BindingType::Texture {
                sample_type: wgpu::TextureSampleType::Float { filterable: true },
                view_dimension: wgpu::TextureViewDimension::D2,
                multisampled: false,
            },
            count: None,
        };
        let layout = device.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor {
            label: None,
            entries: &[
                tex_entry(0),
                tex_entry(1),
                tex_entry(2),
                wgpu::BindGroupLayoutEntry {
                    binding: 3,
                    visibility: wgpu::ShaderStages::FRAGMENT,
                    ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering),
                    count: None,
                },
            ],
        });
        let sampler = device.create_sampler(&wgpu::SamplerDescriptor {
            mag_filter: wgpu::FilterMode::Linear,
            min_filter: wgpu::FilterMode::Linear,
            ..Default::default()
        });
        let views: Vec<_> = planes.iter().map(|t| t.create_view(&Default::default())).collect();
        let video_bind = device.create_bind_group(&wgpu::BindGroupDescriptor {
            label: None,
            layout: &layout,
            entries: &[
                wgpu::BindGroupEntry { binding: 0, resource: wgpu::BindingResource::TextureView(&views[0]) },
                wgpu::BindGroupEntry { binding: 1, resource: wgpu::BindingResource::TextureView(&views[1]) },
                wgpu::BindGroupEntry { binding: 2, resource: wgpu::BindingResource::TextureView(&views[2]) },
                wgpu::BindGroupEntry { binding: 3, resource: wgpu::BindingResource::Sampler(&sampler) },
            ],
        });
        let video_layout = device.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor {
            label: None,
            bind_group_layouts: &[Some(&layout)],
            ..Default::default()
        });
        let target = [Some(wgpu::ColorTargetState { format, blend: None, write_mask: wgpu::ColorWrites::ALL })];
        let video_pipeline = device.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
            label: Some("video"),
            layout: Some(&video_layout),
            vertex: wgpu::VertexState {
                module: &shader,
                entry_point: Some("vs_video"),
                buffers: &[],
                compilation_options: Default::default(),
            },
            fragment: Some(wgpu::FragmentState {
                module: &shader,
                entry_point: Some("fs_video"),
                targets: &target,
                compilation_options: Default::default(),
            }),
            primitive: Default::default(),
            depth_stencil: None,
            multisample: Default::default(),
            multiview_mask: None,
            cache: None,
        });
        let rect_layout = device.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor::default());
        let rect_pipeline = device.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
            label: Some("rects"),
            layout: Some(&rect_layout),
            vertex: wgpu::VertexState {
                module: &shader,
                entry_point: Some("vs_rect"),
                buffers: &[Some(wgpu::VertexBufferLayout {
                    array_stride: std::mem::size_of::<Rect>() as u64,
                    step_mode: wgpu::VertexStepMode::Instance,
                    attributes: &wgpu::vertex_attr_array![0 => Float32x4, 1 => Float32x4],
                })],
                compilation_options: Default::default(),
            },
            fragment: Some(wgpu::FragmentState {
                module: &shader,
                entry_point: Some("fs_rect"),
                targets: &target,
                compilation_options: Default::default(),
            }),
            primitive: Default::default(),
            depth_stencil: None,
            multisample: Default::default(),
            multiview_mask: None,
            cache: None,
        });
        let rects = device.create_buffer(&wgpu::BufferDescriptor {
            label: None,
            size: (MAX_RECTS * std::mem::size_of::<Rect>()) as u64,
            usage: wgpu::BufferUsages::VERTEX | wgpu::BufferUsages::COPY_DST,
            mapped_at_creation: false,
        });
        Ok(Renderer {
            surface,
            device,
            queue,
            video_pipeline,
            rect_pipeline,
            planes,
            video_bind,
            rects,
            rect_list: Vec::with_capacity(MAX_RECTS),
            adapter_info,
            present_mode,
            last_split: [0.0; 3],
        })
    }

    /// Uploads a yuv420p frame.
    pub fn upload_video(&self, frame: &ffmpeg_next::frame::Video) {
        for (p, tex) in self.planes.iter().enumerate() {
            let size = tex.size();
            let stride = frame.stride(p) as u32;
            self.queue.write_texture(
                wgpu::TexelCopyTextureInfo { texture: tex, mip_level: 0, origin: wgpu::Origin3d::ZERO, aspect: wgpu::TextureAspect::All },
                &frame.data(p)[..(stride * size.height) as usize],
                wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(stride), rows_per_image: Some(size.height) },
                size,
            );
        }
    }

    /// Draws the frame and presents it. Returns false if the surface had no texture.
    pub fn draw(&mut self, show_video: bool) -> bool {
        let t0 = crate::host::abs();
        let frame = match self.surface.get_current_texture() {
            wgpu::CurrentSurfaceTexture::Success(f) | wgpu::CurrentSurfaceTexture::Suboptimal(f) => f,
            _ => return false,
        };
        let t1 = crate::host::abs();
        let view = frame.texture.create_view(&Default::default());
        let n = self.rect_list.len().min(MAX_RECTS);
        if n > 0 {
            self.queue.write_buffer(&self.rects, 0, bytemuck::cast_slice(&self.rect_list[..n]));
        }
        let mut enc = self.device.create_command_encoder(&Default::default());
        {
            let mut pass = enc.begin_render_pass(&wgpu::RenderPassDescriptor {
                label: None,
                color_attachments: &[Some(wgpu::RenderPassColorAttachment {
                    view: &view,
                    resolve_target: None,
                    depth_slice: None,
                    ops: wgpu::Operations {
                        load: wgpu::LoadOp::Clear(wgpu::Color { r: 0.04, g: 0.04, b: 0.08, a: 1.0 }),
                        store: wgpu::StoreOp::Store,
                    },
                })],
                ..Default::default()
            });
            if show_video {
                pass.set_pipeline(&self.video_pipeline);
                pass.set_bind_group(0, &self.video_bind, &[]);
                pass.draw(0..3, 0..1);
            }
            if n > 0 {
                pass.set_pipeline(&self.rect_pipeline);
                pass.set_vertex_buffer(0, self.rects.slice(..));
                pass.draw(0..6, 0..n as u32);
            }
        }
        self.queue.submit([enc.finish()]);
        let t2 = crate::host::abs();
        self.queue.present(frame);
        let t3 = crate::host::abs();
        self.last_split = [(t1 - t0) as f64 / 1e6, (t2 - t1) as f64 / 1e6, (t3 - t2) as f64 / 1e6];
        true
    }
}
