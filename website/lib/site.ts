export const REPO = 'bolorundurowb/a2ui-dotnet'
export const REPO_URL = `https://github.com/${REPO}`
export const BASE_PATH = process.env.NEXT_PUBLIC_BASE_PATH ?? ''

/** Prefix a public asset path with the GitHub Pages base path. */
export function asset(path: string) {
  return `${BASE_PATH}${path}`
}

export function editUrl(sourcePath: string) {
  return `${REPO_URL}/edit/master/${sourcePath}`
}

export function blobUrl(sourcePath: string) {
  return `${REPO_URL}/blob/master/${sourcePath}`
}
