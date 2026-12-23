// npm run test:browser (Microsoft Edge, no internet connection required)
import {chromium} from 'playwright-core'
import {pathToFileURL} from 'node:url'
import assert from 'node:assert/strict'
import {readFile} from 'node:fs/promises'

const browser=await chromium.launch({channel:'msedge',headless:true})
try {
  const context=await browser.newContext({locale:'vi-VN',offline:true})
  const page=await context.newPage()
  const errors=[]
  page.on('pageerror',e=>errors.push(e.message))
  page.on('request',r=>{if(/^https?:/.test(r.url()))errors.push(r.url())})
  page.on('dialog',d=>d.accept())
  page.setDefaultTimeout(7500)
  await page.goto(pathToFileURL('dist/LichTuan.html').href)
  await page.click('#create')
  const fill=(name,value)=>page.fill('dialog [name='+name+']',value)
  await fill('title','Họp giao ban <thử> & báo cáo')
  await fill('date','2027-01-06')
  await fill('time','08:30')
  await page.click('summary')
  await fill('guests','Tổ 1\nTổ 2')
  await page.click('dialog .primary')
  await page.click('.entry')
  await fill('place','Hội trường')
  await page.click('dialog .primary')
  await page.reload()
  assert.match(await page.innerText('.entry'),/Hội trường/)
  await page.click('#next')
  assert.equal(await page.locator('.entry').count(),0)
  await page.click('#prev')
  await page.click('#search')
  await page.fill('#query','giao ban')
  assert.equal(await page.locator('.entry').count(),1)
  await page.click('#export')
  const download=page.waitForEvent('download')
  await page.click('dialog .primary')
  const bytes=await readFile(await (await download).path())
  await page.click('.entry')
  await page.click('#delete')
  assert.equal(await page.locator('.entry').count(),0)
  const doc=await context.newPage()
  await doc.setContent('<meta charset="utf-8"><h2>Giấy mời họp đánh giá kết quả</h2><p>Thời gian: 8 giờ 30 phút, ngày 06/01/2027</p><p>Địa điểm: Phòng A</p>')
  const pdf=await doc.pdf()
  // Render a second, independent invitation as pixels only, with no text layer.
  await doc.setContent('<style>@page{size:A4;margin:0}body{margin:0}canvas{width:100%;display:block}</style><canvas width="1650" height="2250"></canvas>')
  await doc.evaluate(()=>{
    const ctx=document.querySelector('canvas').getContext('2d')
    ctx.fillStyle='white'
    ctx.fillRect(0,0,1650,2250)
    ctx.fillStyle='black'
    ctx.font='bold 50px Arial'
    ctx.fillText('GIẤY MỜI',640,195)
    ctx.font='40px Arial'
    ctx.fillText('Họp giao ban tháng ba',180,340)
    ctx.fillText('Thời gian: 14 giờ 30 phút, ngày 15 tháng 03 năm 2027.',180,450)
    ctx.fillText('Địa điểm: Phòng họp tầng hai.',180,560)
  })
  const scan={name:'Scan.pdf',mimeType:'application/pdf',buffer:await doc.pdf({preferCSSPageSize:true})}
  await doc.evaluate(()=>{
    document.body.insertAdjacentHTML('afterbegin','<h2 style="break-after:page">Giấy mời họp giao ban tháng ba</h2>')
  })
  const mixed={...scan,name:'Mixed.pdf',buffer:await doc.pdf({preferCSSPageSize:true})}
  await doc.close()
  await page.setInputFiles('#files',[
    {name:'Lich.docx',mimeType:'application/vnd.openxmlformats-officedocument.wordprocessingml.document',buffer:bytes},
    {name:'Moi.pdf',mimeType:'application/pdf',buffer:pdf}
  ])
  await page.waitForSelector('article')
  assert.equal(await page.locator('article').count(),2)
  assert.equal(await page.locator('.transcript').count(),0)
  assert.equal(await page.locator('article [name=title]').last().inputValue(),'Họp đánh giá kết quả')
  await page.click('dialog .primary')
  assert.equal(await page.locator('.entry').count(),2)
  await page.locator('.entry').first().click()
  assert.equal(await page.inputValue('[name=guests]'),'Tổ 1\nTổ 2')
  assert.equal(await page.inputValue('[name=title]'),'Họp giao ban <thử> & báo cáo')
  await page.click('.modalHead .cancel')
  page.setDefaultTimeout(30000)
  await page.setInputFiles('#files',scan)
  await page.click('#stop')
  await page.waitForSelector('#drop:enabled')
  assert.equal(await page.locator('#modal[open]').count(),0)
  await page.setInputFiles('#files',[scan,mixed])
  await page.waitForSelector('#modal[open]')
  assert.equal(await page.locator('.transcript pre').count(),2)
  assert.match(await page.locator('.transcript h3').last().textContent(),/Mixed.pdf · Trang 2/)
  for(const box of await page.locator('article').all()){
    assert.equal(await box.locator('[name=title]').inputValue(),'Họp giao ban tháng ba')
    assert.equal(await box.locator('[name=date]').inputValue(),'2027-03-15')
    assert.equal(await box.locator('[name=time]').inputValue(),'14:30')
  }
  assert.equal(await page.locator('article input:checked').count(),1)
  await page.click('dialog .primary')
  assert.match(await page.innerText('.entry'),/14:30/)
  await page.click('#export')
  const exporting=page.waitForEvent('download')
  await page.click('dialog .primary')
  const exported=await readFile(await (await exporting).path())
  await page.setInputFiles('#files',{name:'OCR.docx',mimeType:'application/vnd.openxmlformats-officedocument.wordprocessingml.document',buffer:exported})
  await page.waitForSelector('#modal[open]')
  assert.equal(await page.inputValue('article textarea'),'Họp giao ban tháng ba')
  assert.equal(await page.inputValue('article [name=date]'),'2027-03-15')
  assert.equal(await page.inputValue('article [name=time]'),'14:30')
  await page.click('.modalHead .cancel')
  await page.setViewportSize({width:390,height:844})
  assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),390)
  assert.deepEqual(errors,[])
  console.log('OK: offline, edit, storage, search, Word, PDF, OCR, mixed pages, cancel, duplicate, export, mobile')
} finally {
  await browser.close()
}
