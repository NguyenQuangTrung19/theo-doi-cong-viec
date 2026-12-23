import {build} from 'esbuild'
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs'
import {gzipSync} from 'node:zlib'
import {zipSync,strToU8} from 'fflate'
const read = name=>readFileSync(name,'utf8')
const as64 = name=>JSON.stringify(readFileSync(name).toString('base64'))
const modules = 'node_modules/'
const pdf=modules+'pdfjs-dist/'
const packaging=process.argv[2]==='--package'
if(packaging && process.argv.length!==3)throw Error('Bản công khai không nhận dữ liệu lịch.')
const seed = !packaging && process.argv[2] ? JSON.parse(read(process.argv[2])) : []
// Keep OCR separate from the main script. Parse and unpack it only for scans.
const engine=modules+'tesseract.js-core/tesseract-core-simd-lstm'
const ocr=await build({
  entryPoints:['ocr-worker.js'],bundle:true,minify:true,write:false,format:'iife',target:'chrome130',
  define:{
    VIE_DATA:as64(modules+'@tesseract.js-data/vie/4.0.0_best_int/vie.traineddata.gz'),
    OCR_CORE:JSON.stringify(gzipSync(readFileSync(engine+'.wasm'),{level:9}).toString('base64'))
  }
})
const worker=read(engine+'.js')+'\n'+ocr.outputFiles[0].text
const bundle = await build({
  entryPoints:['app.js'],bundle:true,minify:true,write:false,format:'iife',target:'chrome130',
  define:{
    PDF_WORKER:as64(pdf+'build/pdf.worker.min.mjs'),TEMPLATE:as64('mau.docx'),
    JBIG2:as64(pdf+'wasm/jbig2.wasm'),OPENJPEG:as64(pdf+'wasm/openjpeg.wasm'),
    'import.meta.url':'location.href', SEED:JSON.stringify(seed)
  }
})
const fonts=['manrope','inter'].map(name=>{
  const dir=modules+'@fontsource-variable/'+name+'/'
  return read(dir+'wght.css').split('/* '+name+'-vietnamese')[1]
    .replace(/^.*?\*\//,'').replace(/url\(\.\/(.*?)\)/g,(_,path)=>'url(data:font/woff2;base64,'+readFileSync(dir+path).toString('base64')+')')
}).join('\n')
const licenses=['pdfjs-dist','lucide','fflate','@fontsource-variable/manrope','@fontsource-variable/inter','tesseract.js-core']
  .map(name=>name+'\n'+read(modules+name+'/LICENSE')).join('\n\n')
  +['JBIG2','OPENJPEG','PDFJS_JBIG2','PDFJS_OPENJPEG'].map(name=>'\n'+read(pdf+'wasm/LICENSE_'+name)).join('')
  +'\nVietnamese traineddata for Tesseract (Apache-2.0), distributed via @tesseract.js-data/vie.'
const html=read('index.html').replace('/*STYLES*/',()=>fonts+read('app.css'))
  .replace('/*OCR*/',()=>worker.replace(/<\/script/gi,'<\\/script'))
  .replace('/*BUNDLE*/',()=>bundle.outputFiles[0].text.replace(/<\/script/gi,'<\\/script'))
  .replace('<!--LEGAL-->',()=>'<script type="text/plain" id="licenses">'+licenses+'</script>')
mkdirSync('dist',{recursive:true})
writeFileSync(seed.length?'dist/LichTuan-NoiBo.html':'dist/LichTuan.html',html)
// Pack only the clean page generated in memory, never the contents of dist/.
if(packaging)writeFileSync('LichTuan.zip',zipSync({'LichTuan.html':strToU8(html)},{mtime:new Date(2000,0,1)}))
