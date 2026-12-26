import {execFileSync} from 'node:child_process'
import {existsSync,mkdirSync,readFileSync,readdirSync,writeFileSync} from 'node:fs'
import {join,resolve} from 'node:path'
import assert from 'node:assert/strict'
const env=process.env
const profiles={
  'xcode-27':{xcode:'27.2',iosSdk:'27.2',dotnet:'10.0.405',workload:'10.0.405.1',iosPack:'27.2.10029'},
  'macos-26':{xcode:'26.6',iosSdk:'26.5',dotnet:'10.0.401',workload:'10.0.401',iosPack:'26.5.10318'}
}
const profile=profiles[env.MMP_IOS_ENVIRONMENT || 'xcode-27']
assert.ok(profile,'Unknown iOS environment')
assert.equal(process.platform,'darwin')
assert.equal(process.arch,'arm64')
assert.equal(env.GITHUB_EVENT_NAME,'workflow_dispatch')
const app=resolve('MMP/NativeCSharp'), photos=resolve('MMP/MmpIOS/prepare-photos.sh')
// Change the SDK pin only in the disposable Actions checkout.
if(env.MMP_IOS_ENVIRONMENT==='macos-26')
  writeFileSync(join(app,'global.json'),JSON.stringify({sdk:{version:profile.dotnet,rollForward:'disable'}},null,2)+'\n')
const out=join(env.RUNNER_TEMP,'mmp-ios')
mkdirSync(out)
process.chdir(app)
const run=(cmd,...args)=>execFileSync(cmd,args,{stdio:'inherit'})
const get=(cmd,...args)=>execFileSync(cmd,args,{encoding:'utf8'}).trim()
console.log(env.ImageVersion,env.DEVELOPER_DIR,env.DOTNET_ROOT)
run('sw_vers')
run('df','-h',out)
run('sysctl','hw.memsize')
run('xcodebuild','-version')
assert.equal(get('xcodebuild','-version').split('\n')[0],'Xcode '+profile.xcode)
assert.equal(get('xcrun','--sdk','iphoneos','--show-sdk-version'),profile.iosSdk)
run('which','dotnet')
run('dotnet','--info')
assert.equal(get('dotnet','--version'),profile.dotnet)
run('dotnet','workload','install','ios','--version',profile.workload)
run('dotnet','workload','list')
const set=get('dotnet','workload','--version')
console.log(set)
assert.equal(set,profile.workload)
const packs=join(env.DOTNET_ROOT,'packs')
const ios=readdirSync(packs).filter(x=>x.startsWith('Microsoft.iOS.Sdk.net10.0') && existsSync(join(packs,x,profile.iosPack)))
console.log(ios,profile.iosPack)
assert.ok(ios.length)
const repo='godotengine/godot-builds', tag='4.8-stable'
const release=JSON.parse(readFileSync(join(env.RUNNER_TEMP,'godot-release.json'),'utf8'))
assert.equal(release.tag_name,tag)
function download(name){
  const asset=release.assets.find(a=>a.name===name)
  assert.ok(asset,'Missing Godot release asset: '+name)
  assert.match(asset.digest,/^sha256:[a-f0-9]{64}$/)
  const path=join(out,name)
  run('curl','-fsSL','--retry','3','https://github.com/'+repo+'/releases/download/'+tag+'/'+name,'-o',path)
  const hash=get('shasum','-a','256',path).split(' ')[0]
  assert.equal('sha256:'+hash,asset.digest)
  if(name.endsWith('.zip'))assert.equal(hash,'71418f020fb7e90fdf87c8ff5c2dc9c260b650bde52fada4ba55d191cb9e6f22')
  if(name.endsWith('.tpz'))assert.equal(hash,'f2c760514f465d963bd50a213e3f13c8eac1dd225cd2ed1985f854e80ff79cfd')
  console.log(name,hash)
  return path
}
run('ditto','-x','-k',download('Godot_v4.8-stable_mono_macos.arm64.zip'),out)
const engine=join(out,'Godot_mono.app/Contents/MacOS/Godot')
const version=get(engine,'--headless','--version')
console.log(engine,version)
assert.ok(version.startsWith('4.8.stable.mono.'))
const templates=join(env.HOME,'Library/Application Support/Godot/export_templates/4.8.stable.mono')
mkdirSync(templates,{recursive:true})
run('unzip','-jo',download('Godot_v4.8-stable_mono_export_templates.tpz'),'templates/ios.zip','templates/version.txt','-d',templates)
assert.equal(readFileSync(join(templates,'version.txt'),'utf8').trim(),'4.8.stable.mono')
console.log(templates)
if(env.BUILD_IPA!=='true')process.exit(0)
run('dotnet','build','-c','Debug')
run(engine,'--headless','--path',app,'--import')
process.chdir(out)
run(engine,'--headless','--path',app,'--export-release','MMP iPad',join(out,'MMP.ipa'))
const flags=get('bash',photos,'MMP/MMP-Info.plist',join(out,'Photos.o'))
run('xcodebuild','-project','MMP.xcodeproj','-scheme','MMP','-configuration','Release','-sdk','iphoneos',
  '-destination','generic/platform=iOS','-derivedDataPath',join(out,'Derived'),flags,
  'CODE_SIGNING_ALLOWED=NO','CODE_SIGNING_REQUIRED=NO','CODE_SIGN_IDENTITY=','DEVELOPMENT_TEAM=','build')
const bundle='Payload/MMP.app',bin=bundle+'/MMP',plist=bundle+'/Info.plist'
mkdirSync('Payload')
run('ditto','Derived/Build/Products/Release-iphoneos/MMP.app',bundle)
assert.equal(get('plutil','-extract','UIRequiresFullScreen','raw',plist),'true')
const orientations=JSON.parse(get('plutil','-extract','UISupportedInterfaceOrientations~ipad','json','-o','-',plist))
assert.deepEqual(orientations,['UIInterfaceOrientationLandscapeLeft','UIInterfaceOrientationLandscapeRight'])
assert.ok(existsSync(bundle+'/MMP.pck'))
run('lipo',bin,'-verify_arch','arm64')
run('plutil','-lint',plist)
for(const [key,value] of Object.entries({CFBundleIdentifier:'org.masimasipainter',CFBundleDisplayName:'MMP',UIFileSharingEnabled:'true',LSSupportsOpeningDocumentsInPlace:'true',DTPlatformName:'iphoneos'}))
  assert.equal(get('plutil','-extract',key,'raw',plist),value)
assert.ok(get('find','.', '-iname','*MasiMasiPainter*.a','-o','-iname','*MasiMasiPainter*.dylib','-o','-iname','*MasiMasiPainter*.xcframework'))
run('otool','-L',bin)
run('ditto','-c','-k','--keepParent','Payload','MMP.ipa')
run('unzip','-tq','MMP.ipa')
run('shasum','-a','256','MMP.ipa')
