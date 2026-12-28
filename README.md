# Step n Time

A dance rhythm game that plays StepMania/ITGmania songs and charts, with its own modern UI, a first-class chart editor, and (later) an online service for profiles, leaderboards and chart sharing.

> Status: **pre-alpha / design phase.** No playable code yet. See the [roadmap](docs/guide/roadmap.md) and [architecture decision records](docs/adr/index.md).

## Goals

- Import StepMania `.sm` / `.ssc` songs and charts with timing accuracy matching ITGmania.
- Convert everything into a documented, versioned, diff-friendly native chart format.
- ITG-style gameplay: ITG, FA+ and EX scoring, dance single and double.
- Windows first, with nothing that would prevent Linux and macOS. Development works on all three.
- No C++ in our code base.

## Documentation

Read the docs at https://kthompson.github.io/stepntime/.

The docs site uses [VitePress](https://vitepress.dev/) with [pnpm](https://pnpm.io/) (enable it with `corepack enable`):

```sh
cd docs
pnpm install
pnpm dev      # local preview at http://localhost:5173/stepntime/
pnpm build    # static site in docs/.vitepress/dist
```

## License

Dual-licensed under either of

- Apache License, Version 2.0 ([LICENSE-APACHE](LICENSE-APACHE))
- MIT license ([LICENSE-MIT](LICENSE-MIT))

at your option. Unless you explicitly state otherwise, any contribution intentionally submitted for inclusion in this project shall be dual-licensed as above, without any additional terms or conditions.

Step n Time does not ship or redistribute StepMania songs, music or packs.
