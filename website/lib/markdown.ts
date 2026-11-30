export type Heading = { id: string; text: string; level: 2 | 3 | 4 }

export type Block =
  | { type: 'heading'; level: 2 | 3 | 4; id: string; text: string }
  | { type: 'paragraph'; text: string }
  | { type: 'list'; ordered: boolean; items: string[] }
  | { type: 'code'; lang: string; code: string }
  | { type: 'table'; header: string[]; align: ('left' | 'right' | 'center')[]; rows: string[][] }

export type ParsedDoc = {
  title: string
  blocks: Block[]
  headings: Heading[]
}

export function stripInline(text: string) {
  return text
    .replace(/\[([^\]]+)\]\([^)]+\)/g, '$1')
    .replace(/`([^`]+)`/g, '$1')
    .replace(/\*\*(.+?)\*\*/g, '$1')
}

/** GitHub-compatible heading slug, so links written for the repository keep working. */
export function slugify(text: string) {
  return stripInline(text)
    .toLowerCase()
    .replace(/[^\p{L}\p{N}\s-]/gu, '')
    .trim()
    .replace(/\s+/g, '-')
}

function splitRow(line: string) {
  const cells: string[] = []
  let current = ''
  let inCode = false
  const trimmed = line.trim().replace(/^\|/, '')
  for (let i = 0; i < trimmed.length; i++) {
    const char = trimmed[i]
    if (char === '`') inCode = !inCode
    if (char === '\\' && trimmed[i + 1] === '|') {
      current += '|'
      i++
      continue
    }
    if (char === '|' && !inCode) {
      cells.push(current.trim())
      current = ''
      continue
    }
    current += char
  }
  if (current.trim()) cells.push(current.trim())
  return cells
}

const SEPARATOR = /^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?\s*$/
const LIST_ITEM = /^(\s*)([-*]|\d+\.)\s+(.*)$/

export function parseMarkdown(source: string): ParsedDoc {
  const lines = source.replace(/\r\n/g, '\n').split('\n')
  const blocks: Block[] = []
  const headings: Heading[] = []
  const seen = new Map<string, number>()
  let title = ''
  let i = 0

  const startsTable = (index: number) =>
    (lines[index] ?? '').trimStart().startsWith('|') && SEPARATOR.test(lines[index + 1] ?? '')
  const startsBlock = (index: number) => {
    const line = lines[index] ?? ''
    return (
      !line.trim() ||
      line.startsWith('```') ||
      /^#{1,6}\s+/.test(line) ||
      startsTable(index) ||
      LIST_ITEM.test(line)
    )
  }

  while (i < lines.length) {
    const line = lines[i]

    if (!line.trim()) {
      i++
      continue
    }

    if (line.startsWith('```')) {
      const lang = line.slice(3).trim()
      const code: string[] = []
      i++
      while (i < lines.length && !lines[i].startsWith('```')) code.push(lines[i++])
      i++
      blocks.push({ type: 'code', lang, code: code.join('\n').replace(/\s+$/, '') })
      continue
    }

    const heading = /^(#{1,6})\s+(.*)$/.exec(line)
    if (heading) {
      const level = heading[1].length
      const text = heading[2].trim()
      i++
      if (level === 1) {
        title = stripInline(text)
        continue
      }
      let id = slugify(text)
      const count = seen.get(id) ?? 0
      seen.set(id, count + 1)
      if (count > 0) id = `${id}-${count}`
      const lvl = Math.min(level, 4) as 2 | 3 | 4
      blocks.push({ type: 'heading', level: lvl, id, text })
      if (lvl <= 3) headings.push({ id, text: stripInline(text), level: lvl as 2 | 3 })
      continue
    }

    if (startsTable(i)) {
      const header = splitRow(line)
      const align = splitRow(lines[i + 1]).map((cell) =>
        cell.startsWith(':') && cell.endsWith(':') ? 'center' : cell.endsWith(':') ? 'right' : 'left',
      ) as ('left' | 'right' | 'center')[]
      i += 2
      const rows: string[][] = []
      while (i < lines.length && lines[i].trimStart().startsWith('|')) rows.push(splitRow(lines[i++]))
      blocks.push({ type: 'table', header, align, rows })
      continue
    }

    const item = LIST_ITEM.exec(line)
    if (item) {
      const ordered = /\d/.test(item[2])
      const items: string[] = []
      while (i < lines.length) {
        const match = LIST_ITEM.exec(lines[i])
        if (!match) break
        let text = match[3]
        i++
        while (i < lines.length && lines[i].trim() && !LIST_ITEM.test(lines[i]) && /^\s+/.test(lines[i])) {
          text += ` ${lines[i].trim()}`
          i++
        }
        items.push(text)
        if (i < lines.length && !lines[i].trim() && LIST_ITEM.test(lines[i + 1] ?? '')) i++
      }
      blocks.push({ type: 'list', ordered, items })
      continue
    }

    const paragraph: string[] = [line.trim()]
    i++
    while (i < lines.length && !startsBlock(i)) paragraph.push(lines[i++].trim())
    blocks.push({ type: 'paragraph', text: paragraph.join(' ') })
  }

  return { title, blocks, headings }
}
