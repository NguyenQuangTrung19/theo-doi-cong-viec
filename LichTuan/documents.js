import {unzipSync,zipSync,strFromU8,strToU8} from 'fflate'
import {createScanner,needsOCR} from './ocr.js'
import {add,display,getDate,parseLetter,parseRow,period,plain,simpleTable,weekdays} from './schedule.js'

const w = 'http://schemas.openxmlformats.org/wordprocessingml/2006/main'
const parts = (node,tag) => Array.from(node.getElementsByTagNameNS(w,tag))
const xml = data => {
  const doc = new DOMParser().parseFromString(strFromU8(data),'application/xml')
  if(doc.querySelector('parsererror')) throw Error('Nội dung Word bị lỗi.')
  return doc
}
function paragraph(p) {
  return parts(p,'t').map(e=>e.textContent).join('')
}
function cells(row) {
  return parts(row,'tc').map(c=>parts(c,'p').map(p=>plain(paragraph(p))).filter(Boolean).join('\n'))
}
function readWord(bytes) {
  const file = unzipSync(bytes,{filter:f=>f.name==='word/document.xml' && f.originalSize<24*1024*1024})
  if(!file['word/document.xml']) throw Error('Cần file .docx hợp lệ, không khóa và có nội dung dưới 24 MB.')
  const doc = xml(file['word/document.xml'])
  const rows=[]
  for(const t of parts(doc,'tbl')) {
    const lines=parts(t,'tr').map(cells)
    const header=lines.findIndex(row=>/buổi/iu.test(row[1]) && /nội dung công tác/iu.test(plain(row[2]||'')))
    if(header<0) {
      rows.push(...simpleTable(lines))
      continue
    }
    let date=''
    for(const row of lines.slice(header+1)) {
      date=getDate(row[0]||'') || date
      const event=parseRow(row,date)
      if(event)rows.push(event)
    }
  }
  return rows.length ? rows : parseLetter(parts(doc,'p').map(paragraph).join('\n'))
}

function textLines(items) {
  const lines=[]
  for(const item of items.toSorted((a,b)=>b.y-a.y)) {
    let line = lines.at(-1)
    if(!line || line.y-item.y>2.6) {
      line={y:item.y,items:[]}
      lines.push(line)
    }
    line.items.push(item)
  }
  return lines.map(l=>{
    let last=-Infinity, s=''
    for(const item of l.items.sort((a,b)=>a.x-b.x)) {
      s+=(item.x-last>1.6 ? ' ':'')+item.text
      last=item.x+item.width
    }
    return plain(s)
  }).join('\n')
}

// Read printed grids by locating their actual borders. Merged dates and
// sessions can sit several rows below the first meeting of the day.
function borders(length, isBorder) {
  const found=[]
  for(let i=0;i<length;i++) if(isBorder(i) && (!found.length || i-found.at(-1)>5)) found.push(i)
  return found
}
async function readGrid(page,items,state) {
  const view=page.getViewport({scale:2})
  const canvas=document.createElement('canvas')
  const width=canvas.width=Math.ceil(view.width), height=canvas.height=Math.ceil(view.height)
  if(width*height>9000000) return []
  const ctx=canvas.getContext('2d')
  await page.render({canvasContext:ctx,viewport:view}).promise
  const data=ctx.getImageData(0,0,width,height).data
  function rule(x,y,dx,dy,n) {
    let dark=0, streak=0
    for(let k=0;k<n;k++) {
      if(data[((y+k*dy)*width+x+k*dx)*4]<185) dark++
      else dark=0
      streak=Math.max(streak,dark)
    }
    return streak
  }
  const cols=borders(width,x=>rule(x,0,0,1,height)>height*.13)
  if(cols.length!==10) return []
  const rows=borders(height,y=>rule(cols[2]+6,y,1,0,cols[3]-cols[2]-12)>(cols[3]-cols[2])*.86)
  const points=items.map(p=>({...p,px:p.x*2+Math.min(6,p.width),py:height-p.y*2-6}))
  const field=(c,top,bottom)=>textLines(points.filter(p=>p.px>=cols[c] && p.px<cols[c+1] && p.py>=top && p.py<bottom))
  const result=[]
  for(let i=0;i<rows.length-1;i++) {
    const top=rows[i],bottom=rows[i+1]
    const content=field(2,top,bottom)
    if(!content || /nội dung công tác/iu.test(plain(content)))continue
    const startsDay=y=>rule(cols[0]+5,y,1,0,cols[1]-cols[0]-10)>(cols[1]-cols[0])*.72
    const first=rows.slice(0,i+1).findLast(startsDay) ?? rows[0]
    const last=rows.slice(i+1).find(startsDay) ?? rows.at(-1)
    state.date=getDate(field(0,first,last)) || state.date
    result.push(parseRow(Array.from({length:9},(_,c)=>plain(field(c,top,bottom))),state.date))
  }
  return result
}
let pdfEngine
// Scanners can store pages as JBIG2 or JPEG 2000 instead of ordinary JPEG.
class EmbeddedPDFData {
  async fetch({kind,filename}){
    if(kind==='wasmUrl' && filename==='jbig2.wasm')return decode(JBIG2)
    if(kind==='wasmUrl' && filename==='openjpeg.wasm')return decode(OPENJPEG)
    throw Error('Không có tài nguyên PDF ngoại tuyến cho '+filename)
  }
}
async function readPDF(bytes,{signal=new AbortController().signal,forceOCR=false,progress=()=>{},onScan=()=>{}}) {
  if(!pdfEngine) {
    pdfEngine=await import('pdfjs-dist/build/pdf.mjs')
    const worker=Uint8Array.fromBase64 ? Uint8Array.fromBase64(PDF_WORKER) : decode(PDF_WORKER)
    pdfEngine.GlobalWorkerOptions.workerSrc=URL.createObjectURL(new Blob([worker],{type:'text/javascript'}))
  }
  const task=pdfEngine.getDocument({data:bytes,useSystemFonts:true,isEvalSupported:false,disableFontFace:true,
    BinaryDataFactory:EmbeddedPDFData,useWorkerFetch:false})
  const scanner=createScanner(signal)
  try {
    const pdf=await task.promise
    const pages=[], rows=[], state={date:''}
    for(let n=1;n<=pdf.numPages;n++) {
      signal.throwIfAborted()
      progress(n,pdf.numPages,false,0)
      const page=await pdf.getPage(n)
      const content=await page.getTextContent()
      const items=content.items.filter(i=>i.str?.trim()).map(i=>({
        x:i.transform[4],y:i.transform[5],width:i.width,text:i.str.normalize('NFC')
      }))
      let text=textLines(items)
      if(forceOCR || await needsOCR(page,text,pdfEngine.OPS)){
        progress(n,pdf.numPages,true,0)
        const scan=await scanner.read(page,value=>progress(n,pdf.numPages,true,value))
        if(scan.text.trim()){
          onScan({...scan,page:n})
          text=normalizeScan(scan.text)
        }
      } else if(/nội dung công tác/iu.test(plain(text)) && /chủ trì/iu.test(plain(text))) {
        const entries=await readGrid(page,items,state)
        if(!entries.length && /\d{1,2}[gh:]\d{2}/iu.test(text))
          throw Error('Không tách được các cột lịch PDF. Hãy nhập bảng Word gốc.')
        rows.push(...entries)
      }
      pages.push(text)
      page.cleanup()
    }
    if(!pages.join('').trim()) throw Error('Không nhận dạng được chữ trong PDF. Hãy kiểm tra chiều trang và độ rõ của bản quét.')
    if(rows.length)return rows
    // Join continuations (e.g. a heading on page 1 and times on page 2),
    // but don't use the first invitation's heading for a new invitation.
    const letters=[]
    let section=''
    for(const page of pages){
      if(/(?:^|\n)\s*(?:giấy mời|thư mời|thông báo)\s*(?:\n|$)/iu.test(page.slice(0,700))
        && section && parseLetter(section).some(e=>e.time)){
        letters.push(...parseLetter(section))
        section=''
      }
      section+=page+'\n'
    }
    return letters.concat(parseLetter(section))
  } finally {
    scanner.dispose()
    await task.destroy()
  }
}

// Restrict common OCR repairs to fixed phrases and numeric time fields.
// The review screen retains the unmodified text for comparison.
export function normalizeScan(text){
  return text.normalize('NFC')
    .replace(/gi[ầấà]y m[ởờ]i/giu,'Giấy mời')
    .replace(/hội ngh[ỉi](?!\p{L})/giu,'hội nghị')
    .replace(/trực tuy[ểề]n/giu,'trực tuyến')
    .replace(/t[ôồ]ng kết/giu,'tổng kết')
    .replace(/phòng,\s*ch[ồỗ]ng/giu,'phòng, chống')
    .replace(/chống tham những/giu,'chống tham nhũng')
    .replace(/(,\s*[\p{Ll} ]{2,30})\.\n(?=\p{Ll})/gu,'$1,\n')
    .replace(/(?<![\p{L}\d])[oO](?=\d\s*(?:giờ|[gh:]))/gu,'0')
    .replace(/(\d\s*(?:giờ|[gh:])\s*)([0-5oO][0-9oO])(?=\s|[.,;]|$)/giu,
      (_,prefix,minutes)=>prefix+minutes.replace(/[oO]/g,'0'))
    .replace(/(\d{1,2}\s*giờ(?:\s*\d{1,2}\s*phút)?[,.]?)\s*\n(?=\s*(?:thứ|ngày))/giu,'$1 ')
}

export async function extract(file,options={}) {
  if(!/\.(docx|pdf)$/i.test(file.name))throw Error('Chỉ hỗ trợ .docx và .pdf. Với file .doc, hãy lưu lại thành .docx.')
  if(file.size>30*1024*1024)throw Error('File lớn hơn 30 MB. Hãy tách thành các file nhỏ hơn.')
  const bytes=new Uint8Array(await file.arrayBuffer())
  try {
    return /\.pdf$/i.test(file.name) ? await readPDF(bytes,options) : readWord(bytes)
  } catch(e) {
    if(options.signal?.aborted)throw options.signal.reason
    if(e.name==='PasswordException')throw Error('Hãy bỏ mật khẩu PDF trước khi nhập.')
    if(e instanceof Error && /^(PDF|Không|Cần|Nội dung)/.test(e.message))throw e
    console.error(e)
    throw Error('Không đọc được file. Hãy kiểm tra định dạng hoặc lưu lại bản không có mật khẩu.')
  }
}

function decode(data) {
  return Uint8Array.from(atob(data),c=>c.charCodeAt(0))
}
export function exportWeek(events,start,number,issue,signer) {
  const files=unzipSync(decode(TEMPLATE))
  const doc=xml(files['word/document.xml'])
  const [year,month,day]=issue.split('-')
  const slots={
    '{{week}}':`(Lịch tuần thứ ${number} từ ngày ${display(start)} đến ngày ${display(add(start,6))})`,
    '{{issue}}': issue ? `Hòa Hội, ngày ${day} tháng ${month} năm ${year}` : 'Hòa Hội, ngày      tháng      năm      ',
    '{{signer}}': signer,
  }
  for(const t of parts(doc,'t')) if(Object.hasOwn(slots,t.textContent))t.textContent=slots[t.textContent]
  const table=parts(doc,'tbl')[1]
  const proto=parts(table,'tr').at(-1)
  proto.remove()
  for(let i=0;i<7;i++) {
    const date=add(start,i)
    const dayEvents=events.filter(e=>e.date===date)
    let firstOfDay=true
    for(const session of ['Sáng','Chiều','Tối']) {
      const list=dayEvents.filter(e=>period(e.time)===session)
      if(!list.length && (session==='Tối' || i>=5 && session==='Chiều'))continue
      if(!list.length)list.push({})
      list.forEach((e,j)=>{
        const row=proto.cloneNode(true)
        const values=[firstOfDay?weekdays[i]+'\n'+display(date):'',j?'':session,
          e.time? e.time.replace(':','g')+'. '+e.title:'',e.chair,e.guests,e.prepare,e.place,e.lead,e.staff]
        parts(row,'tc').forEach((cell,c)=>{
          const prop=parts(cell,'tcPr')[0]
          if(c<2) {
            const merge=doc.createElementNS(w,'w:vMerge')
            merge.setAttributeNS(w,'w:val',(c===0?firstOfDay:j===0)?'restart':'continue')
            prop.insertBefore(merge,parts(prop,'tcBorders')[0]||prop.firstChild.nextSibling)
          }
          const p=parts(cell,'p')[0]
          const lines=(values[c]||'').split('\n')
          lines.forEach((line,index)=>{
            const node=index ? p.cloneNode(true):p
            parts(node,'t')[0].textContent=line.replace(/[\x00-\x08\x0b\x0c\x0e-\x1f]/g,'')
            if(index)cell.appendChild(node)
          })
        })
        // Keep short days together across page breaks, and keep the end
        // of the weekend grid with the distribution/signature block.
        const lastOfDay = session===(i<5?'Chiều':'Sáng') && j===list.length-1
        if(i>=5 || (!lastOfDay && session!=='Tối' && dayEvents.length<=5)) {
          for(const prop of parts(row,'pPr')) {
            const style=parts(prop,'pStyle')[0]
            prop.insertBefore(doc.createElementNS(w,'w:keepNext'),style?.nextSibling||null)
          }
        }
        firstOfDay=false
        table.appendChild(row)
      })
    }
  }
  files['word/document.xml']=strToU8(new XMLSerializer().serializeToString(doc))
  return new Blob([zipSync(files)],{type:'application/vnd.openxmlformats-officedocument.wordprocessingml.document'})
}
