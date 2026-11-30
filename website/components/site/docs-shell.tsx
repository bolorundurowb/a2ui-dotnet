import Link from 'next/link'
import type { Heading } from '@/lib/markdown'
import type { DocEntry } from '@/lib/nav'
import { ArticleFooter } from './article-footer'
import { DocsNav } from './docs-nav'
import { Toc } from './toc'

export function DocsShell({
  entry,
  title,
  headings,
  children,
}: {
  entry: DocEntry
  title: string
  headings: Heading[]
  children: React.ReactNode
}) {
  return (
    <div className="mx-auto grid max-w-[90rem] gap-x-10 px-4 sm:px-6 lg:grid-cols-[15rem_minmax(0,1fr)] xl:grid-cols-[15rem_minmax(0,1fr)_14rem]">
      <aside className="sticky top-14 hidden h-[calc(100dvh-3.5rem)] overflow-y-auto py-8 pr-2 lg:block">
        <DocsNav />
      </aside>

      <main id="main" className="min-w-0 py-8 lg:py-12">
        <article className="mx-auto max-w-[46rem]">
          <nav aria-label="Breadcrumb" className="text-sm text-muted-foreground">
            <ol className="flex flex-wrap items-center gap-2">
              <li>
                <Link href="/docs/" className="hover:text-foreground">
                  Docs
                </Link>
              </li>
              <li aria-hidden>/</li>
              <li>{entry.group}</li>
            </ol>
          </nav>
          <h1 className="mt-4 text-4xl font-semibold tracking-tight text-balance sm:text-[2.75rem] sm:leading-[1.1]">
            {title}
          </h1>
          <p className="mt-4 text-lg leading-relaxed text-pretty text-muted-foreground">{entry.description}</p>
          <div className="mt-6 border-t pt-2">{children}</div>
          <ArticleFooter entry={entry} />
        </article>
      </main>

      <aside className="sticky top-14 hidden h-[calc(100dvh-3.5rem)] overflow-y-auto py-12 xl:block">
        <Toc headings={headings} />
      </aside>
    </div>
  )
}
