import { randomBytes, randomUUID } from 'node:crypto'
import { link, mkdir, readFile, unlink, writeFile } from 'node:fs/promises'

const directory = new URL('../.run/visual-studio/', import.meta.url)
const settings = new URL('appsettings.Hub36VisualStudio.json', directory)
await mkdir(directory, { recursive: true })

const createSettings = () => ({
  Demo: true,
  DbPrefix: 'Hub36VisualStudio_',
  JwtKey: randomBytes(48).toString('base64'),
  InternalKey: randomBytes(48).toString('base64'),
  Services: {
    Identity: 'http://127.0.0.1:5201',
    Computer: 'http://127.0.0.1:5202',
    Session: 'http://127.0.0.1:5203',
    Food: 'http://127.0.0.1:5204',
    Billing: 'http://127.0.0.1:5205',
  },
})

try {
  await readFile(settings)
} catch (error) {
  if (error.code !== 'ENOENT') throw error
  const temporary = new URL(randomUUID() + '.tmp', directory)
  await writeFile(temporary, JSON.stringify(createSettings(), null, 2), { flag: 'wx', mode: 0o600 })
  try {
    // Publish complete settings and retain the keys if another build created them first.
    await link(temporary, settings)
  } catch (publishError) {
    if (publishError.code !== 'EEXIST') throw publishError
  } finally {
    await unlink(temporary)
  }
}
