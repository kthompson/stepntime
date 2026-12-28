import { defineConfig } from 'vitepress'

// [file slug, sidebar title]; keep in sync with docs/adr/index.md
const adrs: [string, string][] = [
  ['0001-record-architecture-decisions', 'Record architecture decisions'],
  ['0002-import-stepmania-content-own-ui', 'Import StepMania content, own UI'],
  ['0003-no-cpp', 'No C++; C libraries allowed'],
  ['0004-language', 'Strongly typed language: C# or Rust'],
  ['0005-native-chart-format-yaml', 'Native chart format: strict-subset YAML'],
  ['0006-rational-beat-positions', 'Rational beat positions'],
  ['0007-itgmania-reference-and-lua-oracle', 'ITGmania as reference; Lua oracle'],
  ['0008-scoring-systems', 'Scoring: ITG, FA+ and EX'],
  ['0009-own-online-service', 'Own online service, no GrooveStats'],
  ['0010-platform-targets', 'Platform targets'],
  ['0011-monorepo-and-licence', 'Monorepo and dual licence'],
  ['0012-docs-vitepress', 'Docs site with VitePress'],
  ['0013-noteskin-converter', 'Noteskins via converter'],
  ['0014-typescript-tooling', 'TypeScript tooling'],
  ['0015-one-file-per-song', 'One file per song'],
]

export default defineConfig({
  title: 'Step n Time',
  description: 'A dance rhythm game that plays StepMania content',
  // Project site path on GitHub Pages; set DOCS_BASE=/ to serve from the root.
  base: process.env.DOCS_BASE ?? '/stepntime/',
  cleanUrls: true,
  lastUpdated: true,
  themeConfig: {
    nav: [
      { text: 'Guide', link: '/guide/vision' },
      { text: 'Design', link: '/design/chart-format' },
      { text: 'ADRs', link: '/adr/' },
      { text: 'Research', link: '/research/' },
      { text: 'Contributing', link: '/contributing/' },
    ],
    sidebar: {
      '/guide/': [
        {
          text: 'Guide',
          items: [
            { text: 'Vision', link: '/guide/vision' },
            { text: 'Roadmap', link: '/guide/roadmap' },
            { text: 'Glossary', link: '/guide/glossary' },
          ],
        },
        {
          text: 'Process',
          items: [
            { text: 'Experiments', link: '/process/experiments' },
            { text: 'Experiment reports', link: '/experiments/' },
          ],
        },
      ],
      '/process/': [
        {
          text: 'Process',
          items: [
            { text: 'Experiments', link: '/process/experiments' },
            { text: 'Experiment reports', link: '/experiments/' },
          ],
        },
      ],
      '/experiments/': [
        {
          text: 'Experiments',
          items: [
            { text: 'Reports', link: '/experiments/' },
            { text: 'Template', link: '/experiments/template' },
            { text: '0001 Oracle theme', link: '/experiments/0001-oracle-theme' },
            { text: '0002 M1 stack spike', link: '/experiments/0002-stack-spike' },
            { text: '0002 Measurement harness', link: '/experiments/0002-stack-spike-harness' },
            { text: 'Process', link: '/process/experiments' },
          ],
        },
      ],
      '/design/': [
        {
          text: 'Design',
          items: [
            { text: 'Native chart format', link: '/design/chart-format' },
            { text: 'Scoring', link: '/design/scoring' },
            { text: 'Oracle output', link: '/design/oracle-output' },
            { text: 'Glossary', link: '/guide/glossary' },
          ],
        },
      ],
      '/adr/': [
        {
          text: 'Architecture decisions',
          items: [
            { text: 'Index', link: '/adr/' },
            { text: 'Template', link: '/adr/template' },
            ...adrs.map(([slug, title]) => ({ text: `${slug.slice(0, 4)} ${title}`, link: `/adr/${slug}` })),
          ],
        },
      ],
      '/research/': [
        {
          text: 'Research',
          items: [
            { text: 'Overview', link: '/research/' },
            { text: 'ITGmania Lua oracle', link: '/research/itgmania-oracle' },
            { text: 'Engine candidates', link: '/research/engine-candidates' },
            { text: 'Simply Love expectations', link: '/research/simply-love' },
          ],
        },
      ],
      '/contributing/': [
        {
          text: 'Contributing',
          items: [
            { text: 'Workflow', link: '/contributing/' },
            { text: 'Primitives map', link: '/contributing/architecture/primitives' },
          ],
        },
      ],
    },
    search: { provider: 'local' },
  },
})
