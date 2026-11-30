import type { Metadata } from 'next'
import { Prose } from '@/components/docs/prose'
import { DocsShell } from '@/components/site/docs-shell'
import { loadDoc } from '@/lib/content'
import { getEntry } from '@/lib/nav'

const entry = getEntry('/compatibility/')!

export const metadata: Metadata = {
  title: 'Compatibility matrix',
  description: entry.description,
}

export default function CompatibilityPage() {
  const doc = loadDoc(entry)
  return (
    <DocsShell entry={entry} title={doc.title} headings={doc.headings}>
      <Prose blocks={doc.blocks} source={entry.source} />
    </DocsShell>
  )
}
