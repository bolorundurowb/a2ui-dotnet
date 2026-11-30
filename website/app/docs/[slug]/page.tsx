import type { Metadata } from 'next'
import { notFound } from 'next/navigation'
import { Prose } from '@/components/docs/prose'
import { DocsShell } from '@/components/site/docs-shell'
import { loadDoc } from '@/lib/content'
import { DOCS } from '@/lib/nav'

// Pages with their own routes (overview, compatibility) are excluded from the dynamic segment.
const ROUTED = DOCS.filter((doc) => doc.href.startsWith('/docs/') && doc.href !== '/docs/')

function findEntry(slug: string) {
  return ROUTED.find((doc) => doc.href === `/docs/${slug}/`)
}

export const dynamicParams = false

export function generateStaticParams() {
  return ROUTED.map((doc) => ({ slug: doc.href.split('/')[2] }))
}

export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params
  const entry = findEntry(slug)
  return entry ? { title: entry.title, description: entry.description } : {}
}

export default async function DocPage({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params
  const entry = findEntry(slug)
  if (!entry) notFound()
  const doc = loadDoc(entry)

  return (
    <DocsShell entry={entry} title={doc.title} headings={doc.headings}>
      <Prose blocks={doc.blocks} source={entry.source} />
    </DocsShell>
  )
}
