import { execFileSync, spawn } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, rmSync, statSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const environment = { ...process.env }
delete environment.ELECTRON_RUN_AS_NODE

const scriptDirectory = dirname(fileURLToPath(import.meta.url))
const desktopRoot = resolve(scriptDirectory, '..')

const buildMacIconIcns = (sourcePng, targetIcns) => {
  const iconsetDir = `${targetIcns}.iconset`
  rmSync(iconsetDir, { recursive: true, force: true })
  mkdirSync(iconsetDir, { recursive: true })
  try {
    const sizes = [
      [16, 'icon_16x16.png'],
      [32, 'icon_16x16@2x.png'],
      [32, 'icon_32x32.png'],
      [64, 'icon_32x32@2x.png'],
      [128, 'icon_128x128.png'],
      [256, 'icon_128x128@2x.png'],
      [256, 'icon_256x256.png'],
      [512, 'icon_256x256@2x.png'],
      [512, 'icon_512x512.png'],
      [1024, 'icon_512x512@2x.png'],
    ]
    for (const [size, fileName] of sizes) {
      execFileSync('sips', ['-z', String(size), String(size), sourcePng, '--out', join(iconsetDir, fileName)], {
        stdio: 'ignore',
      })
    }
    execFileSync('iconutil', ['-c', 'icns', iconsetDir, '-o', targetIcns], {
      stdio: 'ignore',
    })
  } finally {
    rmSync(iconsetDir, { recursive: true, force: true })
  }
}

const prepareMacDevelopmentRuntime = () => {
  if (process.platform !== 'darwin') return undefined

  const electronPackagePath = fileURLToPath(import.meta.resolve('electron/package.json'))
  const electronPackageDirectory = dirname(electronPackagePath)
  const electronPackage = JSON.parse(readFileSync(electronPackagePath, 'utf8'))
  const runtimeDirectory = join(
    electronPackageDirectory,
    '..',
    '.cache',
    'peonyai-electron',
    electronPackage.version,
    'v4',
  )
  const sourceApplication = join(electronPackageDirectory, 'dist', 'Electron.app')
  const targetApplication = join(runtimeDirectory, 'Peony.app')
  const infoPlist = join(targetApplication, 'Contents', 'Info.plist')
  const targetIcns = join(targetApplication, 'Contents', 'Resources', 'electron.icns')
  const sourceLogoPng = join(desktopRoot, 'public', 'logo-mac.png')
  let requiresSigning = false

  if (!existsSync(targetApplication)) {
    mkdirSync(runtimeDirectory, { recursive: true })
    execFileSync('ditto', [sourceApplication, targetApplication])
    requiresSigning = true
  }

  const metadata = {
    CFBundleDisplayName: 'Peony',
    CFBundleName: 'Peony',
    CFBundleIdentifier: 'com.shuaihuadu.peony.dev',
  }

  for (const [key, value] of Object.entries(metadata)) {
    const currentValue = execFileSync(
      'plutil',
      ['-extract', key, 'raw', '-o', '-', infoPlist],
      { encoding: 'utf8' },
    ).trim()
    if (currentValue === value) continue

    execFileSync('plutil', ['-replace', key, '-string', value, infoPlist])
    requiresSigning = true
  }

  if (existsSync(sourceLogoPng)) {
    const needsIconRebuild =
      requiresSigning ||
      !existsSync(targetIcns) ||
      statSync(sourceLogoPng).mtimeMs > statSync(targetIcns).mtimeMs
    if (needsIconRebuild) {
      buildMacIconIcns(sourceLogoPng, targetIcns)
      requiresSigning = true
    }
  }

  if (requiresSigning) {
    execFileSync(
      'codesign',
      ['--force', '--deep', '--sign', '-', targetApplication],
      { stdio: 'inherit' },
    )
    try {
      execFileSync(
        '/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister',
        ['-f', targetApplication],
        { stdio: 'ignore' },
      )
    } catch {
      // Best-effort LaunchServices registration for macOS Notification Center icon/name.
    }
  }

  return runtimeDirectory
}

const developmentRuntime = prepareMacDevelopmentRuntime()
if (developmentRuntime) {
  environment.ELECTRON_EXEC_PATH = join(
    developmentRuntime,
    'Peony.app',
    'Contents',
    'MacOS',
    'Electron',
  )
}

const packagePath = fileURLToPath(import.meta.resolve('electron-vite/package.json'))
const cliPath = join(dirname(packagePath), 'bin/electron-vite.js')
const childProcess = spawn(process.execPath, [cliPath, ...process.argv.slice(2)], {
  env: environment,
  stdio: 'inherit',
})

for (const signal of ['SIGINT', 'SIGTERM']) {
  process.once(signal, () => childProcess.kill(signal))
}

childProcess.once('error', (error) => {
  console.error(error)
  process.exitCode = 1
})

childProcess.once('exit', (code, signal) => {
  if (signal) {
    process.kill(process.pid, signal)
    return
  }

  process.exit(code ?? 1)
})