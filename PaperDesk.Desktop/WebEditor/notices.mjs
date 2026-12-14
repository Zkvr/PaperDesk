import { readFile, readdir, writeFile } from 'node:fs/promises'

const { packages } = JSON.parse(await readFile('package-lock.json', 'utf8'))
const sections = ['PaperDesk Windows editor — third-party notices']
for (const [directory, info] of Object.entries(packages)) {
  if (!directory.startsWith('node_modules/') || info.dev) continue
  const metadata = JSON.parse(await readFile(directory + '/package.json', 'utf8'))
  if (metadata.version !== info.version || metadata.license !== 'MIT' || info.license !== metadata.license) {
    throw new Error('Review editor license and installed version for ' + metadata.name)
  }
  sections.push(metadata.name + ' ' + info.version + ' — ' + metadata.license)
  let hasLicense = false
  for (const file of (await readdir(directory)).sort()) {
    if (/^(license|licence)(\.|$)/i.test(file)) hasLicense = true
    if (/^(license|licence|notice)(\.|$)/i.test(file)) sections.push(await readFile(directory + '/' + file, 'utf8'))
  }
  if (!hasLicense) throw new Error('Missing license for ' + metadata.name)
}
await writeFile('THIRD-PARTY-NOTICES.txt', sections.join('\n\n'), 'utf8')
