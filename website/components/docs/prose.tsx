import type { Block } from '@/lib/markdown'
import { stripInline } from '@/lib/markdown'
import { CodeBlock } from './code-block'
import { Inline } from './inline'

const LONG_CELL = 200

function Table({ block, source }: { block: Extract<Block, { type: 'table' }>; source: string }) {
  const longest = Math.max(...block.rows.flat().map((cell) => cell.length), 0)

  if (longest > LONG_CELL) {
    return (
      <ul className="my-6 flex flex-col gap-3">
        {block.rows.map((row, index) => (
          <li key={index} className="rounded-xl border bg-card p-4 sm:p-5">
            <p className="text-base font-semibold text-foreground">
              <Inline text={row[0]} source={source} />
            </p>
            <dl className="mt-3 flex flex-col gap-3">
              {row.slice(1).map((cell, cellIndex) => (
                <div key={cellIndex}>
                  <dt className="text-xs font-semibold tracking-wide text-muted-foreground uppercase">
                    {stripInline(block.header[cellIndex + 1] ?? '')}
                  </dt>
                  <dd className="mt-1 text-[0.9375rem] leading-relaxed text-foreground/90">
                    <Inline text={cell} source={source} />
                  </dd>
                </div>
              ))}
            </dl>
          </li>
        ))}
      </ul>
    )
  }

  return (
    <div
      className="my-6 overflow-x-auto rounded-xl border"
      tabIndex={0}
      role="region"
      aria-label="Table, scrollable"
    >
      <table className="w-full min-w-max border-collapse text-left text-sm">
        <thead className="bg-muted/60">
          <tr>
            {block.header.map((cell, index) => (
              <th
                key={index}
                scope="col"
                className="border-b px-4 py-2.5 font-semibold text-foreground"
                style={{ textAlign: block.align[index] }}
              >
                <Inline text={cell} source={source} />
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {block.rows.map((row, rowIndex) => (
            <tr key={rowIndex} className="border-b last:border-b-0">
              {row.map((cell, cellIndex) => (
                <td
                  key={cellIndex}
                  className="px-4 py-2.5 align-top text-foreground/90 tabular-nums"
                  style={{ textAlign: block.align[cellIndex] }}
                >
                  <Inline text={cell} source={source} />
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

export function Heading({
  level,
  id,
  children,
  label,
}: {
  level: 2 | 3 | 4
  id: string
  children: React.ReactNode
  label: string
}) {
  const Tag = `h${level}` as 'h2' | 'h3' | 'h4'
  const size =
    level === 2
      ? 'mt-14 mb-4 text-2xl font-semibold tracking-tight'
      : level === 3
        ? 'mt-10 mb-3 text-xl font-semibold tracking-tight'
        : 'mt-8 mb-2 text-base font-semibold'
  return (
    <Tag id={id} className={`group scroll-mt-24 text-balance ${size}`}>
      {children}
      <a
        href={`#${id}`}
        className="ml-2 text-muted-foreground opacity-0 transition-opacity group-hover:opacity-100 focus-visible:opacity-100"
        aria-label={`Link to section: ${label}`}
      >
        #
      </a>
    </Tag>
  )
}

export function Prose({ blocks, source }: { blocks: Block[]; source: string }) {
  return (
    <div className="text-[1.0625rem] leading-[1.75] text-foreground/90">
      {blocks.map((block, index) => {
        switch (block.type) {
          case 'heading':
            return (
              <Heading key={index} level={block.level} id={block.id} label={stripInline(block.text)}>
                <Inline text={block.text} source={source} />
              </Heading>
            )
          case 'paragraph':
            return (
              <p key={index} className="my-4 text-pretty">
                <Inline text={block.text} source={source} />
              </p>
            )
          case 'list': {
            const List = block.ordered ? 'ol' : 'ul'
            return (
              <List
                key={index}
                className={`my-4 flex flex-col gap-2 pl-6 marker:text-muted-foreground ${block.ordered ? 'list-decimal' : 'list-disc'}`}
              >
                {block.items.map((item, itemIndex) => (
                  <li key={itemIndex} className="pl-1 text-pretty">
                    <Inline text={item} source={source} />
                  </li>
                ))}
              </List>
            )
          }
          case 'code':
            return <CodeBlock key={index} code={block.code} lang={block.lang} />
          case 'table':
            return <Table key={index} block={block} source={source} />
        }
      })}
    </div>
  )
}
