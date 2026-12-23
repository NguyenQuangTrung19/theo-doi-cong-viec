// A document can contain both text and scanned pages. A page number or a
// signature overlay alone should not suppress recognition of the image.
export async function needsOCR(page,text,ops){
  const letters=text.match(/\p{L}/gu)?.length||0
  if(!letters || (text.match(/\uFFFD/g)?.length||0)>letters/4)return true
  if(letters>180)return false
  const list=await page.getOperatorList()
  return list.fnArray.some((op,i)=>{
    const args=list.argsArray[i]
    if(op===ops.paintImageXObject)return args[1]*args[2]>160000
    if(op===ops.paintInlineImageXObject)return args[0].width*args[0].height>160000
    return false
  })
}

async function raster(page,signal){
  const base=page.getViewport({scale:1})
  const scale=Math.min(3.2,Math.sqrt(6500000/(base.width*base.height)),6000/Math.max(base.width,base.height))
  const viewport=page.getViewport({scale})
  const canvas=document.createElement('canvas')
  const width=canvas.width=Math.ceil(viewport.width)
  const height=canvas.height=Math.ceil(viewport.height)
  const ctx=canvas.getContext('2d',{alpha:false,willReadFrequently:true})
  const render=page.render({canvasContext:ctx,viewport,background:'white'})
  const cancel=()=>render.cancel()
  signal.addEventListener('abort',cancel,{once:true})
  try{
    await render.promise
    signal.throwIfAborted()
    const rgba=ctx.getImageData(0,0,width,height).data
    const pixels=new Uint8Array(width*height)
    let ink=0
    for(let i=0,j=0;i<pixels.length;i++,j+=4){
      const gray=(77*rgba[j]+150*rgba[j+1]+29*rgba[j+2])>>8
      pixels[i]=gray
      if(gray<200)ink++
    }
    if(ink<100)return null
    return {pixels,width,height,dpi:Math.max(70,Math.round(72*scale))}
  }finally{
    signal.removeEventListener('abort',cancel)
    canvas.width=canvas.height=0
  }
}

// One isolated worker per PDF. Reuse its language data for all pages, then
// release its WASM heap and in-memory filesystem, including on cancellation.
export function createScanner(signal){
  let worker
  function dispose(){worker?.terminate()}
  async function read(page,onProgress){
    signal.throwIfAborted()
    const image=await raster(page,signal)
    if(!image)return {text:'',confidence:0}
    if(!worker){
      const src=document.querySelector('#ocr-code').textContent
      const url=URL.createObjectURL(new Blob([src],{type:'text/javascript'}))
      try{worker=new Worker(url)}finally{URL.revokeObjectURL(url)}
    }
    return new Promise((resolve,reject)=>{
      const fail=()=>finish(null,Error('Không nhận dạng được trang '+page.pageNumber+'. Hãy thử bản quét rõ hơn hoặc tách nhỏ PDF.'))
      const cancel=()=>finish(null,signal.reason)
      const timer=setTimeout(fail,120000)
      function finish(result,error){
        clearTimeout(timer)
        signal.removeEventListener('abort',cancel)
        worker.onerror=worker.onmessage=null
        if(error)reject(error)
        else resolve(result)
      }
      signal.addEventListener('abort',cancel,{once:true})
      worker.onerror=fail
      worker.onmessage=({data})=>{
        if(data.error)fail()
        else if('progress' in data)onProgress(data.progress)
        else finish(data)
      }
      worker.postMessage(image,[image.pixels.buffer])
    })
  }
  return {read,dispose}
}
