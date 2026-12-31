import { parseTheme, type ThemeDefinition } from '@/themes/format'

/** Where nginx lists the themes someone added to their own installation (nginx-app.conf). */
const FOLDER = '/themes/'
/** Far more than anyone needs; it only keeps a folder that is something else from being read whole. */
const MAX_FILES = 50
const MAX_BYTES = 64 * 1024

/** An entry of nginx's JSON listing of a folder. */
interface ListedFile {
  name: string
  type: string
  size?: number
}

const isThemeFile = (entry: unknown): entry is ListedFile => {
  const { name, type, size = 0 } = (entry ?? {}) as Partial<ListedFile>
  return type === 'file' && !!name?.endsWith('.json') && size <= MAX_BYTES
}

/**
 * The themes in the installation's own folder. Empty where there is no such folder, as on a
 * development server, which answers with its page instead. What is wrong with a file goes to the
 * browser's console, for whoever put it there; the other themes still work.
 */
export async function fetchAddedThemes(): Promise<ThemeDefinition[]> {
  const listing = await readJson(FOLDER)
  if (!Array.isArray(listing)) return []
  const files = listing.filter(isThemeFile).slice(0, MAX_FILES)
  const themes = await Promise.all(files.map(({ name }) => readTheme(name)))
  return themes.filter((theme) => theme !== null)
}

async function readTheme(name: string): Promise<ThemeDefinition | null> {
  const { theme, problems } = parseTheme(await readJson(FOLDER + encodeURIComponent(name)))
  if (problems.length > 0) console.warn(`Theme ${name}: ${problems.join('; ')}`)
  return theme
}

/** What a file holds, or null when it is not there or no JSON. Rejects without a connection. */
async function readJson(url: string): Promise<unknown> {
  const response = await fetch(url)
  if (!response.ok || !response.headers.get('Content-Type')?.includes('json')) return null
  return response.json().catch(() => null)
}
