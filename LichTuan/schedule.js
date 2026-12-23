export const weekdays = ['Thứ Hai','Thứ Ba','Thứ Tư','Thứ Năm','Thứ Sáu','Thứ Bảy','Chủ nhật']
export const pad = n => String(n).padStart(2, '0')
export const iso = d => [d.getFullYear(),pad(d.getMonth()+1),pad(d.getDate())].join('-')
export const local = date => new Date(date+'T12:00:00')
export const add = (date,n) => {
  const d = local(date)
  d.setDate(d.getDate()+n)
  return iso(d)
}
export const weekday = date => (local(date).getDay()+6)%7
export const monday = date => add(date,-weekday(date))
export const display = date => date.split('-').reverse().join('/')
export const period = time => time < '12:00' ? 'Sáng' : time < '18:00' ? 'Chiều' : 'Tối'
export function weekNumber(start) {
  // Tuần thứ nhất bắt đầu vào thứ Hai đầu tiên của năm.
  const jan = start.slice(0,4)+'-01-01'
  return Math.floor(Math.round((local(start)-local(jan))/86400000)/7)+1
}
export const order = (a,b) => (a.date+a.time).localeCompare(b.date+b.time)
export const plain = s => s.replace(/\s+/g,' ').trim()
const clean = s => plain(s.replace(/^[-–•*+\s:.,]+|[.:,;\s]+$/g,''))
const datePattern = /(?<![\d/.-])(\d{1,2})(?:\s*[/.-]\s*|\s*tháng\s*)(\d{1,2})(?:\s*[/.-]\s*|\s*năm\s*)(\d{4})(?!\d)/iu
export function getDate(s) {
  const m = s.match(datePattern)
  if (!m) return ''
  const date = [m[3],pad(m[2]),pad(m[1])].join('-')
  return iso(local(date))===date ? date : ''
}
const clockPattern = /(?<![\d/])([01]?\d|2[0-3])\s*(?:(?:giờ|[hg])\s*(?:([0-5]?\d)(?!\d)\s*(?:phút|p\b)?)?|:\s*([0-5]\d)(?!\d))(?![\p{L}\d])/giu
function clock(match) {
  let hour = Number(match[1])
  if(hour<12 && /^\s*(?:chiều|tối)/i.test(match.input.slice(match.index+match[0].length))) hour+=12
  return pad(hour)+':'+pad(match[2]||match[3]||0)
}
export function parseRow(cells,date) {
  const content = plain(cells[2]||'')
  if(!content) return null
  const m = [...content.matchAll(clockPattern)][0]
  const [, , ,chair,guests,prepare,place,lead,staff] = cells
  return {date,time:m ? clock(m) : '',title:m ? content.replace(m[0],'').replace(/^\s*[.:\-–]?\s*/,'') : content,
    chair,guests,prepare,place,lead,staff}
}

const meeting = /(?:hội nghị|cuộc họp|họp |buổi (?:làm việc|họp|gặp mặt)|hội thảo|lễ |tập huấn|giao ban)/iu
function subject(lines) {
  const head = lines.slice(0,35).filter(s=>!/^.{0,55},\s*ngày\s+(?:\d{1,2}\s+)?tháng\s+\d{1,2}\s+năm\s+\d{4}\.?$/iu.test(s)).join(' ')
  const text = head.split(/kính (?:gửi|mời)|(?:\s\d{1,2}\.\s*)?(?:thời gian|địa điểm)\s*[:：]/iu)[0]
  const explicit = head.match(/(?:tên cuộc họp|chủ đề|nội dung(?: cuộc họp)?)\s*[:：]\s*(.+?)(?=\s*(?:[-–•]|\d{1,2}\.)?\s*(?:thời gian|địa điểm|thành phần|chủ trì)\s*[:：]|$)/iu)
  const invite = head.match(/(?:kính mời.{0,160}?\s(?:đến )?(?:tham )?dự|(?:v\/v|về việc)\s+(?:mời )?(?:tham )?dự)\s+(.+?)(?=[.;]|(?:\s+(?:[-–•]|\d{1,2}\.)?\s*(?:thời gian|địa điểm|thành phần|chủ trì)\s*[:：])|$)/iu)
  const summary = text.split(/(?:giấy mời|thư mời|v\/v|về việc|về phối hợp)\s*[:：]?\s*/iu).pop()
    .replace(/đảng cộng sản việt nam/iu,'')
    .split(/(?:[,.]\s*)?ngày\s+\d{1,2}\s+tháng|(?:^|\s)(?:TP\.\s*)?Hồ Chí Minh, ngày|(?:^|\s)thời gian(?: thực hiện)?\s*[:：]?/iu)[0]
  const pos = summary.search(meeting)
  const main = pos>=0 ? summary.slice(pos) : ''
  const fallback = lines.find(l=>meeting.test(l) && !/chính thức:|thời gian|kính (mời|gửi)/iu.test(l))
  let title = clean(explicit?.[1] || main || invite?.[1] || fallback || '')
  if(title.length>320) title = clean(invite?.[1] || fallback || '')
  return title.replace(/^./u,c=>c.toUpperCase())
}

export function parseLetter(input) {
  const lines = input.normalize('NFC').split(/\r?\n/).map(plain).filter(Boolean)
  const title = subject(lines)
  const place = clean(lines.find(l=>/^(?:[-–•]|\d+[.)])?\s*(?:địa điểm|tại)\s*:/iu.test(l))?.split(':').slice(1).join(':') || '')
  const found=[]
  for (let i=0;i<lines.length;i++) {
    const line=lines[i]
    const matches = [...line.matchAll(clockPattern)]
    for(const [j,m] of matches.entries()) {
      const before = line.slice(0,m.index)
      if(/(?:đến|tới|[-–—])\s*$/iu.test(before) && (j || /đến|tới/iu.test(before))) continue
      const next = lines.slice(i+1,i+3).join(' ').split(clockPattern)[0].split(/(?<=\d{4})\s*[.,]\s/)[0]
      const after = line.slice(m.index+m[0].length,matches[j+1]?.index)
      const prev = lines[i-1] || ''
      const date = getDate(after) || getDate(before) || getDate(line) || getDate(line+' '+next)
        || (/ngày|thứ|thời gian/iu.test(prev) && ![...prev.matchAll(clockPattern)].length ? getDate(prev) : '')
      const label = clean(before.replace(/^(?:\d+[.)]|[-–•])?\s*(?:thời gian(?: tổ chức)?\s*[:：]?)?\s*(?:bắt đầu|vào lúc|lúc|từ)?\s*/iu,''))
      const context = label || (/chính thức|kiểm tra|chạy thử|tổng duyệt/iu.test(prev) && ![...prev.matchAll(clockPattern)].length ? clean(prev) : '')
      const setup = /(?:kiểm tra (?:kết nối|đường truyền|kỹ thuật)|chạy thử|tổng duyệt|đón tiếp|thử (?:máy|đường truyền)|đăng ký|có mặt|trước\s*$)/iu.test(context)
      const specific = meeting.test(label) && !/chính thức|ngày|thời gian/iu.test(label) && !getDate(label) && label.length>10
      const fallback = date && !label ? clean(after.replace(datePattern,'').replace(/^.*?ngày\s*[,.:;-]/iu,'')) : ''
      found.push({title:setup ? context : specific ? label : title || fallback, time:clock(m), date, place,
        note:setup?'Chuẩn bị':/chính thức/iu.test(context)?'Chính thức':'', evidence:plain(line+(!getDate(line) && date?' '+next:'')), skip:setup})
    }
  }
  return found.length ? found : [{title,place,date:'',time:'',note:'Cần bổ sung',evidence:lines.slice(0,10).join(' ')}]
}

// Simpler timetables often have a separate clock column or a date and
// clock in a single cell. Retain blank dates only for merged cells.
export function simpleTable(lines) {
  const columns = row => {
    const find = pattern => row.findIndex(s=>pattern.test(plain(s)))
    return {
      title:find(/^(?:nội dung|tên cuộc họp|hoạt động|chương trình|công việc|tiêu đề)/iu),
      date:find(/ngày|thời gian/iu), time:find(/^(?:giờ|thời gian)/iu),
      place:find(/địa điểm|phòng họp/iu), chair:find(/chủ trì/iu), guests:find(/thành phần/iu)
    }
  }
  const index=lines.slice(0,3).findIndex(row=>{
    const c=columns(row)
    return c.title>=0 && c.time>=0 && c.title!==c.time
  })
  if(index<0)return []
  const c=columns(lines[index])
  const result=[]
  let date=''
  for(const row of lines.slice(index+1)) {
    const when=row[c.time]||''
    const dateText=row[c.date]||''
    if(dateText && c.date!==c.time)date=getDate(dateText)
    date=getDate(when)||date
    const match=[...when.matchAll(clockPattern)][0]
    const title=plain(row[c.title]||'')
    if(!title || !match)continue
    result.push({title,date,time:clock(match),place:row[c.place],chair:row[c.chair],guests:row[c.guests],evidence:row.filter(Boolean).join(' · ')})
  }
  return result
}

const words = text => new Set(text.toLowerCase().match(/[\p{L}\d]+/gu))
export function similar(a,b) {
  if(!a.date || !a.time || a.date!==b.date || a.time!==b.time) return false
  const x=words(a.title),y=words(b.title)
  const common = [...x].filter(w=>y.has(w)).length
  return common===x.size && common===y.size || common>=6 && common/Math.min(x.size,y.size)>.84
}
