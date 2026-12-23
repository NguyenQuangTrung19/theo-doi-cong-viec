import test from 'node:test'
import assert from 'node:assert/strict'
import {normalizeScan} from './documents.js'
import {initializeCatalogs,toggleLine} from './catalogs.js'

test('Danh mục mới nhận dữ liệu cũ một lần và không phục hồi mục đã xóa',()=>{
  const data={events:[{place:'Hội trường C',guests:'- Tổ 1;\n- Tổ 2',lead:'Đ/c An'}]}
  const lists=initializeCatalogs(data)
  assert.ok(lists.place.includes('Hội trường C'))
  assert.ok(lists.guests.includes('Tổ 1'))
  assert.ok(lists.lead.includes('Đ/c An'))
  lists.place=[]
  assert.deepEqual(initializeCatalogs(data).place,[])
  assert.equal(data.events[0].place,'Hội trường C')
  assert.equal(toggleLine(data.events[0].guests,'Tổ 1'),'- Tổ 2')
  assert.equal(toggleLine('Tổ 1','Tổ 2'),'Tổ 1\nTổ 2')
})
import {add,getDate,monday,parseLetter,parseRow,period,similar,simpleTable,weekNumber} from './schedule.js'

test('Sửa số 0 bị nhận dạng thành chữ O trong giờ và giữ nguyên tên riêng',()=>{
  const text='GIẦY MỜI\nHội nghị trực tuyển tại xã Hòa Hội\nThời gian: O8 giờ 3O phút,\nngày 22/12/2026'
  const [e]=parseLetter(normalizeScan(text))
  assert.equal(e.title,'Hội nghị trực tuyến tại xã Hòa Hội')
  assert.equal(e.date,'2026-12-22')
  assert.equal(e.time,'08:30')
})

test('Bảng Word có cột ngày, giờ và nội dung riêng',()=>{
  const list=simpleTable([['Ngày','Giờ họp','Nội dung','Địa điểm'],
    ['23/12/2026','8g00','Họp tháng','A'],['','14:15','Họp quý','B']])
  assert.equal(list.length,2)
  assert.equal(list[1].date,'2026-12-23')
  assert.equal(list[1].time,'14:15')
  assert.equal(list[1].title,'Họp quý')
  assert.equal(list[1].place,'B')
})

test('Tuần bắt đầu thứ Hai, kể cả khi qua năm mới',()=>{
  assert.equal(monday('2026-12-27'),'2026-12-21')
  assert.equal(weekNumber('2026-12-21'),51)
  assert.equal(add('2026-12-28',6),'2027-01-03')
  assert.equal(getDate('ngày 31/02/2027'),'')
  assert.equal(period('18:00'),'Tối')
})
test('Giờ chuẩn bị tách riêng và tiêu đề có thể xuống dòng trong PDF',()=>{
  const [prep,meeting]=parseLetter(`ĐƠN VỊ     ĐẢNG CỘNG SẢN VIỆT NAM
V/v phối hợp kết nối phục vụ
Hội nghị trực tuyến triển khai
kế hoạch đào tạo năm 2030
Kính gửi: các đơn vị
- Kiểm tra kết nối đường truyền: 15 giờ 00 phút, ngày 15 tháng 03
năm 2030.
- Hội nghị chính thức: 09 giờ 15 phút, ngày 16 tháng 03 năm 2030.`)
  assert.equal(prep.skip,true)
  assert.equal(prep.date,'2030-03-15')
  assert.equal(meeting.skip,false)
  assert.equal(meeting.time,'09:15')
  assert.equal(meeting.date,'2030-03-16')
  assert.equal(meeting.title,'Hội nghị trực tuyến triển khai kế hoạch đào tạo năm 2030')
})
test('Khoảng thời gian chỉ tạo một cuộc họp, lấy giờ bắt đầu',()=>{
  const entries=parseLetter(`GIẤY MỜI
Kính mời các đồng chí đến dự Hội nghị tổng kết năm 2026.
Thời gian: Từ 08 giờ 30 phút đến 10 giờ 30 phút ngày 23/12/2026
Địa điểm: Hội trường xã`)
  assert.equal(entries.length,1)
  assert.equal(entries[0].title,'Hội nghị tổng kết năm 2026')
  assert.equal(entries[0].place,'Hội trường xã')
  assert.equal(entries[0].time,'08:30')
  assert.equal(entries[0].date,'2026-12-23')
})
test('Nhiều cách ghi giờ trên giấy mời',()=>{
  for(const time of ['07g30','7h30','07:30','07 giờ 30 phút']){
    const [e]=parseLetter(`Giấy mời họp giao ban\nThời gian: ${time} ngày 21-12-2026`)
    assert.equal(e.title,'Họp giao ban')
    assert.equal(e.time,'07:30')
    assert.equal(e.date,'2026-12-21')
  }
  const [unknown]=parseLetter('Hòa Hội, ngày 15 tháng 12 năm 2026\nGiấy mời\nHọp giao ban')
  assert.equal(unknown.date,'')
  assert.equal(unknown.time,'')
})
test('Không bỏ cuộc họp khác chỉ vì cùng giờ',()=>{
  const e=parseRow(['','','08g00. Tham dự Hội nghị tổng kết hoạt động năm 2026','','','','Hội trường A'],'2026-12-24')
  assert.equal(e.place,'Hội trường A')
  assert.equal(similar(e,{...e,title:'Hội nghị tổng kết hoạt động năm 2026'}),true)
  assert.equal(similar(e,{...e,title:'Hội nghị phổ biến thông tin mới'}),false)
  assert.equal(similar(e,{...e,date:'2026-12-25'}),false)
})
