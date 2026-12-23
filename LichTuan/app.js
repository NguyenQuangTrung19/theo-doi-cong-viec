import {createElement, CircleCheck, CircleQuestionMark, Plus, Download, ChevronLeft, ChevronRight, Upload, Search, Ellipsis, X, MapPin, Pencil, Trash2, CalendarDays, TriangleAlert, FileText, Check, Sun, Sunset, Moon, CalendarPlus, LockKeyhole} from 'lucide'
import {add,display,iso,local,monday,order,period,plain,similar,weekdays,weekNumber} from './schedule.js'
import {extract,exportWeek} from './documents.js'
import {setupCatalogs} from './catalogs.js'
import {ChevronDown,ListChecks} from 'lucide'

const $=s=>document.querySelector(s)
const icons={ChevronDown,ListChecks,CircleCheck,CircleQuestionMark,Plus,Download,ChevronLeft,ChevronRight,Upload,Search,Ellipsis,X,MapPin,Pencil,Trash2,CalendarDays,TriangleAlert,FileText,Check,Sun,Sunset,Moon,CalendarPlus,LockKeyhole}
const icon=name=>createElement(icons[name],{width:18,height:18,'stroke-width':1.8,'aria-hidden':true}).outerHTML
for(const i of document.querySelectorAll('[data-icon]')) i.outerHTML=icon(i.dataset.icon)
const escape=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))
const today=()=>iso(new Date())
const seed=SEED
const key='lich-tuan-hoa-hoi-v1'+(seed.length?'-local':'')
let data,failed=false
try{data=JSON.parse(localStorage.getItem(key))}catch{failed=true}
data??={events:seed.map(e=>({...e,id:crypto.randomUUID()})),numbers:{},start:monday(seed[0]?.date||today())}
let start=data.start, month=start.slice(0,7)+'-01', focusDate='', busy=false, timer
const weekEvents=()=>data.events.filter(e=>e.date>=start && e.date<=add(start,6)).sort(order)
const number=()=>data.numbers[start]||weekNumber(start)
const range=()=>display(start)+' – '+display(add(start,6))
function storageStatus(){
  $('#saved').classList.toggle('error',failed)
  $('#saved').innerHTML=failed?icon('TriangleAlert')+'Chưa lưu được trên máy':icon('CircleCheck')+'Đã lưu trên máy'
}
function save(){
  data.start=start
  try{localStorage.setItem(key,JSON.stringify(data));failed=false}catch{failed=true}
  storageStatus()
}
function toast(text){
  clearTimeout(timer)
  $('#toast').textContent=text
  $('#toast').hidden=false
  timer=setTimeout(()=>$('#toast').hidden=true,4000)
}
function changeWeek(date,focus=false){
  start=monday(date)
  month=date.slice(0,7)+'-01'
  focusDate=focus?date:''
  $('#query').value=''
  $('#searchBox').hidden=true
  save()
  render()
}
function renderCalendar(){
  const m=local(month)
  $('#month').textContent=`Tháng ${m.getMonth()+1}, ${m.getFullYear()}`
  const days=new Set(data.events.map(e=>e.date))
  let html=['T2','T3','T4','T5','T6','T7','CN'].map(x=>`<span>${x}</span>`).join('')
  const first=monday(month)
  for(let n=0;n<42;n++){
    const d=add(first,n)
    if(n>=28 && n%7===0 && d.slice(0,7)!==month.slice(0,7))break
    const active=monday(d)===start, selected=focusDate===d || !focusDate && d===today() && active
    html+=`<button data-day="${d}" aria-label="${display(d)}" aria-pressed="${selected}" class="${active?'active':''} ${d===today()?'now':''} ${d.slice(0,7)!==month.slice(0,7)?'dim':''}"><b class="${days.has(d)?'dot':''}">${Number(d.slice(-2))}</b></button>`
  }
  $('#dates').innerHTML=html
}
function renderList(){
  const term=$('#query').value.trim().toLowerCase()
  const events=weekEvents().filter(e=>Object.values(e).join(' ').toLowerCase().includes(term))
  let html=focusDate?`<button class="filter" id="unfilter">Xem cả tuần ${icon('X')}</button>`:''
  if(!events.length && !focusDate) {
    html+=`<div class="empty">${icon(term?'Search':'CalendarPlus')}<h2>${term?'Không tìm thấy lịch phù hợp':'Tuần này chưa có lịch'}</h2>
      <p>${term?'Thử từ khóa khác hoặc xóa bộ lọc.':'Chọn công văn, giấy mời hoặc lịch có sẵn để bắt đầu.'}</p>
      <button data-action="${term?'clear':'import'}">${term?'Xóa tìm kiếm':icon('Upload')+'Nhập văn bản'}</button></div>`
  } else for(let i=0;i<7;i++){
    const date=add(start,i)
    const entries=events.filter(e=>e.date===date)
    if(focusDate && date!==focusDate || !entries.length && term && !focusDate) continue
    html+=`<div class="day ${date===today()?'current':''}">
      <h3>${weekdays[i]}, ${display(date).slice(0,5)}</h3>
      ${date===today()?'<small>Hôm nay</small>':''}<span class="push"></span>
      <span>${entries.length} lịch</span>
      <button class="icon" data-new="${date}" aria-label="Thêm lịch ngày ${display(date)}">${icon('Plus')}</button></div>`
    for(const e of entries){
      const session=period(e.time), index=['Sáng','Chiều','Tối'].indexOf(session)
      html+=`<button class="entry session${index}" data-id="${e.id}">
        <span class="time">${e.time}<small>${icon(['Sun','Sunset','Moon'][index])}${session}</small></span>
        <span class="details"><strong>${escape(e.title)}</strong>${e.place?`<small>${icon('MapPin')}${escape(e.place)}</small>`:''}</span>
        <span class="edit">${icon('Pencil')}</span></button>`
    }
    if(!entries.length)html+='<div class="none">Chưa có lịch</div>'
  }
  $('#list').innerHTML=html
}
function render(){
  $('#week').textContent='Tuần '+number()
  $('#range').innerHTML='<span>'+range()+'</span><span class="short">'+display(start).slice(0,5)+' – '+display(add(start,6))+'</span>'
  renderCalendar()
  renderList()
}
$('#dates').onclick=e=>{
  const date=e.target.closest('[data-day]')?.dataset.day
  if(date)changeWeek(date,date!==focusDate)
}
function turnMonth(n){
  const d=local(month)
  d.setMonth(d.getMonth()+n)
  month=iso(d)
  renderCalendar()
}
$('#backMonth').onclick=()=>turnMonth(-1)
$('#nextMonth').onclick=()=>turnMonth(1)
$('#prev').onclick=()=>changeWeek(add(start,-7))
$('#next').onclick=()=>changeWeek(add(start,7))
$('#today').onclick=()=>changeWeek(today())
$('#search').onclick=()=>{
  $('#searchBox').hidden=!$('#searchBox').hidden
  $('#query').value=''
  if(!$('#searchBox').hidden)$('#query').focus()
  renderList()
}
$('#query').oninput=renderList
$('#list').onclick=e=>{
  const b=e.target.closest('button')
  if(!b)return
  if(b.dataset.id)edit(data.events.find(x=>x.id===b.dataset.id))
  if(b.dataset.new)edit({date:b.dataset.new})
  if(b.dataset.action==='import')$('#files').click()
  if(b.id==='unfilter'||b.dataset.action==='clear')changeWeek(start)
}
const modal=$('#modal')
const choice=setupCatalogs({data,save,icon,escape,modal})
const close=()=>modal.close()
function dialog(title,content,submit,action,extra='',wide=false){
  modal.classList.toggle('wide',wide)
  modal.innerHTML=`<form><div class="flex modalHead"><h2 id="modalTitle">${title}</h2><span class="push"></span><button class="icon cancel" aria-label="Đóng" type="button">${icon('X')}</button></div>
    <div class="body">${content}</div><div class="flex footer">${extra}<span class="push"></span>
    ${action?'<button type="button" class="cancel">Hủy</button>':''}
    <button class="primary" type="submit">${submit}</button></div></form>`
  modal.querySelectorAll('.cancel').forEach(b=>b.onclick=close)
  modal.querySelector('form').onsubmit=e=>{
    e.preventDefault()
    if(action)action(new FormData(e.target))
    else close()
  }
  if(!modal.open)modal.showModal()
  $('.body').scrollTop=0
}
const field=(key,label,value='',type='text',required=false)=>`<label>${label}<input name="${key}" type="${type}" value="${escape(value)}" ${required?'required':''} ${type==='date'?'min="1900-01-01" max="9999-12-31"':''}></label>`
const area=(key,label,value,required=false)=>`<label>${label}<textarea name="${key}" rows="${required?3:2}" ${required?'required':''}>${escape(value)}</textarea></label>`
function basics(e){
  return area('title','Nội dung công tác',e.title,true)+`<div class="pair">${field('date','Ngày',e.date,'date',true)}${field('time','Giờ bắt đầu',e.time,'time',true)}</div>
    ${choice(e,'place')}
    <details class="assign" ${e.id?'open':''}><summary>Phân công và thành phần tham dự</summary>
      ${choice(e,'chair')}${choice(e,'guests')}${choice(e,'prepare')}
      <div class="pair">${choice(e,'lead')}${choice(e,'staff')}</div>
    </details>`
}
function validTitle(box){
  const input=box.querySelector('[name=title]')
  if(input.value.trim())return true
  input.setCustomValidity('Vui lòng nhập nội dung.')
  input.oninput=()=>input.setCustomValidity('')
  input.reportValidity()
  return false
}
function edit(e){
  dialog(e.id?'Chỉnh sửa lịch':'Thêm lịch',basics(e),'Lưu lịch',form=>{
    if(!validTitle(modal))return
    const event=Object.fromEntries(form)
    event.title=plain(event.title)
    if(data.events.some(x=>x.id!==e.id && similar(x,event)) && !confirm('Đã có lịch tương tự cùng giờ. Vẫn lưu mục này?'))return
    if(e.id)Object.assign(e,event)
    else data.events.push({...event,id:crypto.randomUUID()})
    close()
    changeWeek(event.date)
    toast('Đã cập nhật lịch ngày '+display(event.date))
  },e.id?`<button type="button" class="danger" id="delete">${icon('Trash2')}Xóa</button>`:'')
  if(e.id)$('#delete').onclick=()=>{
    if(!confirm('Xóa lịch này khỏi tuần?'))return
    data.events=data.events.filter(x=>x.id!==e.id)
    save()
    render()
    close()
  }
}
$('#create').onclick=()=>edit({date:focusDate||(monday(today())===start?today():start)})
function weekField(){
  return `<label>Số tuần<input type="number" min="1" max="53" value="${number()}" name="week" required></label>`
}
$('#more').onclick=()=>{
  dialog('Tùy chọn tuần',`<p>${range()} · ${weekEvents().length} lịch</p>${weekField()}
    <p>Thay đổi số tuần trên giao diện và tệp xuất. Ngày công tác vẫn giữ nguyên.</p>`,'Lưu',form=>{
      data.numbers[start]=Number(form.get('week'))
      save()
      render()
      close()
    },'<button type="button" class="danger" id="clearWeek">Xóa lịch tuần</button>')
  $('#clearWeek').onclick=()=>{
    if(!confirm(`Xóa toàn bộ ${weekEvents().length} lịch từ ${range()} trên máy? Hãy xuất Word trước nếu cần giữ bản sao.`))return
    data.events=data.events.filter(e=>monday(e.date)!==start)
    changeWeek(start)
    close()
  }
}
$('#export').onclick=()=>{
  const list=weekEvents()
  dialog('Xuất lịch tuần',`<div class="summary">${icon('FileText')}<div><strong>${range()} · ${list.length} lịch</strong><p>Word (.docx) · Khổ A4 ngang · 9 cột</p></div></div>
    <p>Xuất toàn bộ tuần, kể cả các mục đang ẩn khi lọc.</p>
    <div class="pair">${weekField()}${field('issue','Ngày lập lịch',today(),'date')}</div>
    ${field('signer','Họ tên người ký (có thể để trống)')}
    <p>Mẫu Đảng ủy xã Hòa Hội · Phó Chánh Văn phòng</p>`,icon('Download')+'Tải Word',form=>{
      const n=Number(form.get('week'))
      const blob=exportWeek(list,start,n,form.get('issue'),form.get('signer'))
      const link=document.createElement('a')
      link.href=URL.createObjectURL(blob)
      link.download=`Lich-cong-tac-tuan-${n}-${start}.docx`
      link.click()
      setTimeout(()=>URL.revokeObjectURL(link.href),60000)
      data.numbers[start]=n
      save()
      render()
      close()
  })
}
$('#help').onclick=()=>dialog('Hướng dẫn lập lịch',`<div class="instructions">
  <h3>1. Chọn tệp</h3><p>Thả công văn, giấy mời Word (.docx) hoặc PDF vào trang. Với PDF scan, ứng dụng tự nhận dạng chữ tiếng Việt ngay trên máy. Nếu PDF có lớp chữ bị lỗi, chọn “Luôn dùng OCR cho PDF” rồi nhập lại. Nên dùng bản quét rõ, đúng chiều. Với bảng lịch 9 cột, ưu tiên nhập Word.</p>
  <h3>2. Kiểm tra thông tin</h3><p>Đối chiếu tiêu đề, ngày và giờ với văn bản gốc. Phần mềm nhận dạng theo mẫu câu nên có thể bỏ sót hoặc đọc nhầm. Mốc chuẩn bị và mục nghi trùng được bỏ chọn sẵn.</p>
  <h3>3. Hoàn thiện lịch</h3><p>Chọn một ngày trên lịch tháng để lọc. Bấm vào từng lịch để sửa, phân công hoặc xóa. Dùng nút ba chấm để đổi số tuần hay xóa lịch tuần.</p>
  <p>Bấm mũi tên bên phải mỗi ô để chọn từ danh sách hoặc gõ trực tiếp. Mở Phân công và thành phần tham dự để chọn người, đơn vị. Với ô nhiều dòng, bấm lại để bỏ chọn. Vào Danh mục để thêm, sửa hoặc xóa lựa chọn cho các lần sau.</p>
  <h3>4. Xuất Word</h3><p>Chọn Xuất lịch để tải bảng cả tuần. Để tạo PDF, mở kết quả bằng Word rồi chọn Lưu dưới dạng PDF.</p>
  <div class="summary">${icon('LockKeyhole')}<p>Dữ liệu lưu trong trình duyệt trên máy này. Khi chuyển máy, đổi tên tệp hoặc xóa dữ liệu trình duyệt, hãy xuất Word trước.${seed.length?' Bản nội bộ chứa sẵn lịch mẫu, chỉ dùng trong cơ quan.':''}</p></div></div>`,'Đã hiểu')


function review(entries,errors,scans){
  const checked=[]
  const cards=entries.map(({event:e,file},i)=>{
    const duplicate=[...data.events,...checked].some(x=>similar(x,e))
    const sameTime=data.events.some(x=>x.date===e.date && x.time===e.time)
    const select=!duplicate && !e.skip && !entries[i].uncertain
    if(select)checked.push(e)
    const warning=duplicate?'Có thể trùng lịch':sameTime?'Cùng giờ với lịch khác':''
    return `<article>
      <label class="check"><input type="checkbox" ${select?'checked':''}>${i+1}. ${escape(e.note||'Lịch công tác')}${e.date&&e.time?' · '+escape(e.time)+' ngày '+escape(display(e.date)):''}
      ${warning?`<small>${warning}</small>`:''}</label>
      <div class="file">${icon('FileText')}${escape(file)}${entries[i].uncertain?' · OCR chưa rõ, cần đối chiếu':''}</div>
      ${e.evidence?`<blockquote>${escape(e.evidence)}</blockquote>`:''}
      <fieldset>${basics(e)}</fieldset></article>`
  }).join('')
  const warnings=errors.map(t=>`<p class="error">${escape(t)}</p>`).join('')
  const transcript=scans.length ? `<details class="transcript"><summary>Văn bản OCR · ${scans.length} trang</summary>${scans.map(s=>
    `<h3>${escape(s.file)} · Trang ${s.page}</h3><pre>${escape(s.text)}</pre>`).join('')}</details>` : ''
  if(!entries.length)return dialog('Chưa nhập được lịch',warnings,'Đóng')
  dialog('Kiểm tra lịch nhận dạng',`${warnings}<p>Đối chiếu với văn bản gốc và chọn các mục cần thêm. Mốc chuẩn bị và lịch có thể trùng được bỏ chọn sẵn.</p>
    ${transcript}<label class="check all"><input type="checkbox" id="all">Chọn tất cả (${entries.length})</label>${cards}`,
    'Thêm vào lịch',()=>{
      const pending=[]
      for(const [i,card] of articles.entries()){
        if(!card.querySelector('input').checked)continue
        if(!validTitle(card))return
        const {note,skip,evidence,...event}=entries[i].event
        for(const t of card.querySelectorAll('[name]'))event[t.name]=t.value.trim()
        pending.push({...event,id:crypto.randomUUID()})
      }
      const duplicates=pending.filter((e,i)=>[...data.events,...pending.slice(0,i)].some(x=>similar(x,e)))
      if(duplicates.length && !confirm(`${duplicates.length} mục có thể trùng lịch. Vẫn thêm các mục này?`))return
      if(!pending.length)return
      data.events.push(...pending)
      close()
      changeWeek(pending[0].date)
      const weeks=new Set(pending.map(e=>monday(e.date)))
      toast(`Đã thêm ${pending.length} lịch${weeks.size>1?' vào '+weeks.size+' tuần':''}`)
    },'',true)
  const articles=Array.from(modal.querySelectorAll('article'))
  function update(){
    let count=0
    for(const a of articles){
      const selected=a.querySelector('input').checked
      a.querySelector('fieldset').disabled=!selected
      a.classList.toggle('off',!selected)
      if(selected)count++
    }
    $('#all').indeterminate=count>0 && count<articles.length
    $('#all').checked=count===articles.length
    $('.footer .primary').disabled=!count
    $('.footer .primary').textContent=`Thêm vào lịch (${count})`
  }
  $('#all').onchange=()=>{
    for(const a of articles)a.querySelector('input').checked=$('#all').checked
    update()
  }
  for(const a of articles)a.querySelector('input').onchange=update
  update()
}
async function importFiles(files){
  if(busy||modal.open||$('#catalogManager').open||!files.length)return
  busy=true
  $('#drop').disabled=true
  const entries=[], errors=[],scans=[]
  const reading=$('#reading'),bar=$('#progress')
  const controller=new AbortController()
  const {signal}=controller
  const cancel=()=>{controller.abort();reading.close()}
  $('#stop').onclick=reading.oncancel=cancel
  const forceOCR=$('#forceOCR').checked
  reading.showModal()
  try{
    for(const [index,file] of files.entries()){
      $('#readingFile').textContent=file.name
      $('#status').textContent='Đang mở tệp '+(index+1)+'/'+files.length
      bar.removeAttribute('value')
      const pages=[]
      try{
        const events=await extract(file,{
          signal,forceOCR,onScan:s=>pages.push({...s,file:file.name}),
          progress:(n,total,ocr,percent)=>{
            $('#status').textContent=(ocr?'Nhận dạng chữ tiếng Việt':'Đọc PDF')+' · Trang '+n+'/'+total
            bar.max=total
            bar.value=n-1+Math.min(.99,percent/100)
          }
        })
        scans.push(...pages)
        const uncertain=pages.some(p=>p.confidence<65)
        for(const event of events)entries.push({event,file:file.name,uncertain})
      }catch(e){if(!signal.aborted)errors.push(file.name+' — '+e.message)}
      if(signal.aborted)return
    }
    reading.close()
    review(entries,errors,scans)
  }finally{
    reading.close()
    reading.oncancel=$('#stop').onclick=null
    busy=false
    $('#drop').disabled=false
  }
}
$('#drop').onclick=()=>$('#files').click()
$('#files').onchange=e=>{
  importFiles([...e.target.files])
  e.target.value=''
}
document.ondragover=e=>{
  if(e.dataTransfer.types.includes('Files')){
    e.preventDefault()
    if(!busy && !modal.open && !$('#catalogManager').open)$('#drag').hidden=false
  }
}
document.ondragleave=e=>{if(!e.relatedTarget)$('#drag').hidden=true}
document.ondrop=e=>{
  e.preventDefault()
  $('#drag').hidden=true
  importFiles([...e.dataTransfer.files])
}
storageStatus()
render()
