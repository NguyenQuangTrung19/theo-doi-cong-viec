import {gunzipSync} from 'fflate'

// TesseractCore is prepended at build time. No fetch, cache or remote language path.
const unpack = text=>gunzipSync(Uint8Array.fromBase64
  ? Uint8Array.fromBase64(text)
  : Uint8Array.from(atob(text), c=>c.charCodeAt(0)))
let engine,api
async function initialize(){
  engine=await TesseractCore({
    wasmBinary:unpack(OCR_CORE),
    TesseractProgress:value=>postMessage({progress:value})
  })
  engine.FS.writeFile('/vie.traineddata',unpack(VIE_DATA))
  api=new engine.TessBaseAPI()
  if(api.Init('/','vie',1)!==0)throw Error('vie')
  api.SetPageSegMode(3) // Automatic page layout, including multi-column letterheads.
}
self.onmessage=async ({data:{pixels,width,height,dpi}})=>{
  try {
    if(!api)await initialize()
    const ptr=engine._malloc(pixels.length)
    if(!ptr)throw Error('memory')
    try {
      engine.HEAPU8.set(pixels,ptr)
      api.SetImage(ptr,width,height,1,width)
      api.SetSourceResolution(dpi)
      if(api.Recognize(null)!==0)throw Error('recognize')
      postMessage({text:api.GetUTF8Text().normalize('NFC'),confidence:api.MeanTextConf()})
    } finally {
      api.Clear()
      engine._free(ptr)
    }
  }catch{
    postMessage({error:true})
  }
}
