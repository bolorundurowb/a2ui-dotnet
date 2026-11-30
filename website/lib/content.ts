import fs from 'node:fs'
import path from 'node:path'
import { DOCS, type DocEntry } from './nav'
import { parseMarkdown, stripInline, type Block, type ParsedDoc } from './markdown'

const REPOSITORY_ROOT = path.resolve(process.cwd(), '..')
const cache = new Map<string, ParsedDoc>()

export function loadDoc(entry: DocEntry): ParsedDoc {
  const file = entry.source
  const cached = cache.get(file)
  if (cached) return cached
  const parsed = parseMarkdown(fs.readFileSync(path.join(REPOSITORY_ROOT, file), 'utf8'))
  cache.set(file, parsed)
  return parsed
}

export type SearchEntry = {
  title: string
  section?: string
  href: string
  text: string
}

function sectionSnippets(blocks: Block[]) {
  const sections: { id?: string; heading?: string; text: string }[] = [{ text: '' }]
  for (const block of blocks) {
    if (block.type === 'heading') {
      sections.push({ id: block.id, heading: stripInline(block.text), text: '' })
    } else if (block.type === 'paragraph') {
      sections[sections.length - 1].text += ` ${stripInline(block.text)}`
    } else if (block.type === 'list') {
      sections[sections.length - 1].text += ` ${block.items.map(stripInline).join(' ')}`
    }
  }
  return sections
}

/** A small local index, built at export time, so search needs no server. */
export function getSearchIndex(): SearchEntry[] {
  const entries: SearchEntry[] = []
  for (const doc of DOCS) {
    const parsed = loadDoc(doc)
    for (const section of sectionSnippets(parsed.blocks)) {
      const text = section.text.trim().slice(0, 360)
      if (!section.heading) {
        entries.push({ title: doc.title, href: doc.href, text: `${doc.description} ${text}`.slice(0, 360) })
      } else {
        entries.push({
          title: doc.title,
          section: section.heading,
          href: `${doc.href}#${section.id}`,
          text,
        })
      }
    }
  }
  return entries
}
