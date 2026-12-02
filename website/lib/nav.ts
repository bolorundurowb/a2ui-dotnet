export type DocEntry = {
  href: string
  /** Short label for navigation. */
  title: string
  description: string
  /** Path of the source document in the repository. */
  source: string
  group: string
}

export const DOCS: DocEntry[] = [
  {
    href: '/docs/',
    title: 'Overview',
    description: 'Choose a package, install from NuGet and understand what the host owns.',
    source: 'docs/usage/README.md',
    group: 'Getting started',
  },
  {
    href: '/docs/core-quickstart/',
    title: 'Core quickstart',
    description: 'Register a catalogue, apply a form, edit a field and dispatch an action with A2UI.Core.',
    source: 'docs/usage/core.md',
    group: 'Getting started',
  },
  {
    href: '/docs/agent-quickstart/',
    title: 'Agent quickstart',
    description: 'Negotiate catalogues, send a deterministic turn and stream a Direct JSON response.',
    source: 'docs/usage/agent.md',
    group: 'Getting started',
  },
  {
    href: '/docs/function-rpc/',
    title: 'Function RPC',
    description: 'Call functions from the agent to the renderer and back, with correlated replies.',
    source: 'docs/usage/rpc.md',
    group: 'Getting started',
  },
  {
    href: '/docs/renderer-state/',
    title: 'Renderer state',
    description: 'Prepare, commit and acknowledge turns with one RendererState per peer session.',
    source: 'docs/renderer-state.md',
    group: 'Core and Agent guides',
  },
  {
    href: '/docs/direct-json-prompts/',
    title: 'Direct JSON prompts',
    description: 'Generate prompts and skills for Direct JSON output from a request-local registry.',
    source: 'docs/direct-json-prompts.md',
    group: 'Core and Agent guides',
  },
  {
    href: '/docs/express-prompts/',
    title: 'Express prompts',
    description: 'Build Express instructions, skills and examples for compact model output.',
    source: 'docs/express-prompts.md',
    group: 'Core and Agent guides',
  },
  {
    href: '/docs/schema-validation/',
    title: 'Schema validation',
    description: 'The in-house evaluator, wire fidelity rules and differences from upstream fixtures.',
    source: 'docs/schema-validation.md',
    group: 'Core and Agent guides',
  },
  {
    href: '/docs/host-boundaries/',
    title: 'Host boundaries',
    description: 'Default resource limits, how to configure them and what the host must enforce.',
    source: 'docs/host-boundaries.md',
    group: 'Core and Agent guides',
  },
  {
    href: '/docs/aspnetcore-sse/',
    title: 'ASP.NET Core SSE',
    description: 'Ordered server-sent events with an HTTP action return channel, running headlessly.',
    source: 'samples/AspNetCoreSse/README.md',
    group: 'Samples',
  },
  {
    href: '/docs/contributing/',
    title: 'Contributing',
    description: 'Build the SDKs, run verification and preview documentation changes.',
    source: 'CONTRIBUTING.md',
    group: 'Reference',
  },
  {
    href: '/compatibility/',
    title: 'Compatibility matrix',
    description: 'Supported wire version, .NET runtimes and pinned conformance results.',
    source: 'docs/compatibility.md',
    group: 'Reference',
  },
]

const GROUP_ORDER = ['Getting started', 'Core and Agent guides', 'Samples', 'Reference']

export const NAV_GROUPS = GROUP_ORDER.map((title) => ({
  title,
  items: DOCS.filter((doc) => doc.group === title),
}))

export function getEntry(href: string) {
  return DOCS.find((doc) => doc.href === href)
}

export function getNeighbours(href: string) {
  const index = DOCS.findIndex((doc) => doc.href === href)
  return {
    previous: index > 0 ? DOCS[index - 1] : undefined,
    next: index >= 0 && index < DOCS.length - 1 ? DOCS[index + 1] : undefined,
  }
}

/** Map repository source paths to site routes so Markdown links keep working. */
export const ROUTE_BY_SOURCE: Record<string, string> = Object.fromEntries(
  DOCS.map((doc) => [doc.source, doc.href]),
)
