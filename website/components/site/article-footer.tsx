import { ArrowLeft, ArrowRight, Pencil } from 'lucide-react'
import Link from 'next/link'
import { getNeighbours, type DocEntry } from '@/lib/nav'
import { editUrl } from '@/lib/site'

export function ArticleFooter({ entry }: { entry: DocEntry }) {
  const { previous, next } = getNeighbours(entry.href)

  return (
    <footer className="mt-16 border-t pt-8">
      <a
        href={editUrl(entry.source)}
        target="_blank"
        rel="noreferrer noopener"
        className="inline-flex items-center gap-2 text-sm font-medium text-muted-foreground hover:text-foreground"
      >
        <Pencil className="size-4" aria-hidden />
        Edit this page on GitHub
        <span className="sr-only"> (opens in a new tab)</span>
      </a>
      <nav aria-label="Previous and next pages" className="mt-6 grid gap-3 sm:grid-cols-2">
        {previous ? (
          <Link href={previous.href} className="group rounded-xl border bg-card p-4 transition-colors hover:border-primary">
            <span className="flex items-center gap-1.5 text-xs font-medium text-muted-foreground">
              <ArrowLeft className="size-3.5" aria-hidden /> Previous
            </span>
            <span className="mt-1 block font-semibold group-hover:text-primary">{previous.title}</span>
          </Link>
        ) : (
          <span />
        )}
        {next && (
          <Link
            href={next.href}
            className="group rounded-xl border bg-card p-4 text-right transition-colors hover:border-primary sm:col-start-2"
          >
            <span className="flex items-center justify-end gap-1.5 text-xs font-medium text-muted-foreground">
              Next <ArrowRight className="size-3.5" aria-hidden />
            </span>
            <span className="mt-1 block font-semibold group-hover:text-primary">{next.title}</span>
          </Link>
        )}
      </nav>
    </footer>
  )
}
