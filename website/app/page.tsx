import { ArrowRight } from 'lucide-react'
import Link from 'next/link'
import { CodeBlock } from '@/components/docs/code-block'
import { SurfaceDemo } from '@/components/site/surface-demo'
import { readFileSync } from 'node:fs'
import { REPO_URL } from '@/lib/site'

const PACKAGES = [
  {
    name: 'A2UI.Core',
    role: 'Renderer or headless host',
    body: 'Decode messages, register catalogues, resolve bindings and expressions, and dispatch actions with ordered surface state.',
    href: '/docs/core-quickstart/',
  },
  {
    name: 'A2UI.Agent',
    role: 'Agent backend',
    body: 'Negotiate catalogues, validate and stream model output, call renderer functions and handle returned messages.',
    href: '/docs/agent-quickstart/',
  },
]

const sdkProperties = readFileSync('../src/Directory.Build.props', 'utf8')
const version = sdkProperties.match(/<PackageVersion>([^<]+)<\/PackageVersion>/)?.[1]
if (!version) throw new Error('PackageVersion is missing from src/Directory.Build.props')

const INSTALL = `dotnet new console --framework net8.0
dotnet add package A2UI.Core --version ${version} --source $feed`

export default function HomePage() {
  return (
    <main id="main">
      <section className="mx-auto grid max-w-[90rem] items-center gap-12 px-4 py-14 sm:px-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,34rem)] lg:py-24">
        <div>
          <p className="inline-flex rounded-full border bg-card px-3 py-1 text-sm text-muted-foreground">
            A2UI 1.0 &middot; .NET 8 and later
          </p>
          <h1 className="mt-6 max-w-2xl text-5xl font-semibold tracking-tight text-balance sm:text-6xl sm:leading-[1.05]">
            Agent-driven interfaces, built for .NET.
          </h1>
          <p className="mt-6 max-w-xl text-lg leading-relaxed text-pretty text-muted-foreground">
            A community SDK for the A2UI protocol. Let an agent describe a surface as messages; your application
            renders it, owns the state and decides what actually happens.
          </p>
          <div className="mt-8 flex flex-wrap items-center gap-3">
            <Link
              href="/docs/"
              className="inline-flex h-11 items-center gap-2 rounded-md bg-primary px-5 text-sm font-semibold text-primary-foreground transition-opacity hover:opacity-90"
            >
              Read the docs <ArrowRight className="size-4" aria-hidden />
            </Link>
            <a
              href={REPO_URL}
              target="_blank"
              rel="noreferrer noopener"
              className="inline-flex h-11 items-center rounded-md border bg-card px-5 text-sm font-semibold transition-colors hover:bg-muted"
            >
              View on GitHub<span className="sr-only"> (opens in a new tab)</span>
            </a>
          </div>
        </div>
        <SurfaceDemo />
      </section>

      <section className="border-y bg-card/50">
        <div className="mx-auto grid max-w-[90rem] gap-6 px-4 py-14 sm:px-6 md:grid-cols-2">
          {PACKAGES.map((pkg) => (
            <Link
              key={pkg.name}
              href={pkg.href}
              className="group rounded-xl border bg-card p-6 transition-colors hover:border-primary"
            >
              <p className="text-sm text-muted-foreground">{pkg.role}</p>
              <h2 className="mt-1 font-mono text-2xl font-semibold group-hover:text-primary">{pkg.name}</h2>
              <p className="mt-3 leading-relaxed text-pretty text-foreground/80">{pkg.body}</p>
              <span className="mt-5 inline-flex items-center gap-1.5 text-sm font-semibold text-primary">
                Quickstart <ArrowRight className="size-4" aria-hidden />
              </span>
            </Link>
          ))}
        </div>
      </section>

      <section className="mx-auto grid max-w-[90rem] gap-10 px-4 py-16 sm:px-6 lg:grid-cols-2">
        <div>
          <h2 className="text-3xl font-semibold tracking-tight text-balance">Install the preview SDKs</h2>
          <p className="mt-4 max-w-lg leading-relaxed text-pretty text-muted-foreground">
            Add <code className="font-mono text-foreground">A2UI.Core</code> or{' '}
            <code className="font-mono text-foreground">A2UI.Agent</code> to a console project using the local package feed. The host owns the
            model provider, credentials, transport and every external effect.
          </p>
          <div className="mt-5 flex flex-wrap items-center gap-x-6 gap-y-2 text-sm font-semibold text-primary">
            <Link href="/docs/#use-the-local-packages" className="inline-flex items-center gap-1.5">
              Installation details <ArrowRight className="size-4" aria-hidden />
            </Link>
          </div>
        </div>
        <CodeBlock code={INSTALL} lang="powershell" />
      </section>
    </main>
  )
}
