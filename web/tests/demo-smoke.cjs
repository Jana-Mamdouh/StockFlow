const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const root = path.resolve(__dirname, '../dist/browser');
const server = http.createServer((req,res)=>{
 const url=new URL(req.url,'http://localhost');
 const file=path.resolve(root,'.'+(url.pathname==='/'?'/index.html':url.pathname));
 if(!file.startsWith(root+path.sep)){res.writeHead(403).end();return}
 const mime={'.html':'text/html','.js':'application/javascript','.css':'text/css'};
 try{const data=fs.readFileSync(file);res.writeHead(200,{'Content-Type':mime[path.extname(file)]||'application/octet-stream'});res.end(data)}
 catch{res.writeHead(404).end()}
});
(async()=>{
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
 const browser=await chromium.launch({headless:true, ...(process.env.CHROMIUM_PATH?{executablePath:process.env.CHROMIUM_PATH}:{}),args:['--no-sandbox','--disable-dev-shm-usage','--disable-gpu']});
 try {
 const p=await browser.newPage({viewport:{width:1440,height:1000}});
 p.setDefaultTimeout(12000);
 const errors=[];p.on('pageerror',e=>errors.push(e.message));
 const nav=name=>p.locator('nav').getByRole('button',{name:new RegExp('^.*'+name)});
 const shot=async name=>{if(process.env.SCREENSHOTS==='1'){fs.mkdirSync(path.resolve(__dirname,'../../docs'),{recursive:true});await p.screenshot({path:path.resolve(__dirname,'../../docs',name+'.png'),fullPage:true})}};
 const url='http://127.0.0.1:'+server.address().port;
 await p.goto(url+'/?demo=1');
 await p.getByText('Total products',{exact:true}).waitFor();await shot('dashboard');
 await nav('Inventory').click();await p.getByText('16 matching products').waitFor();await shot('inventory');
 assert.equal(await p.locator('tbody tr').count(),8);
 await p.getByRole('button',{name:'Next ›'}).click();await p.getByText('Page 2 of 2').waitFor();
 await p.getByRole('combobox',{name:'Stock status'}).selectOption('out');await p.getByText('1 matching products').waitFor();assert.equal(await p.locator('tbody tr').count(),1);await p.getByRole('combobox',{name:'Stock status'}).selectOption('');await p.getByText('16 matching products').waitFor();
 await p.getByRole('textbox',{name:'Search products'}).fill('Wireless Keyboard');await p.getByText('1 matching products').waitFor();
 await p.getByRole('button',{name:'Reserve',exact:true}).click();await p.getByRole('spinbutton',{name:'Quantity'}).fill('2');
 await p.getByRole('button',{name:'Create order'}).click();await p.getByText('Order created. Stock reserved for 15 minutes.').waitFor();
 await nav('Orders').click();await p.getByText('25 matching orders').waitFor();await shot('orders');
 p.on('dialog',d=>d.accept());
 await p.getByRole('combobox',{name:'Order status'}).selectOption('Pending');await p.getByText('6 matching orders').waitFor();await p.getByRole('button',{name:'Confirm',exact:true}).first().click();await p.getByText('Order confirmed and stock updated.').waitFor();
 await nav('Stock history').click();await p.getByText('Stock ledger').waitFor();await p.locator('tbody tr').first().waitFor();await shot('history');
 await nav('Low stock').click();await p.getByRole('heading',{name:'Out of stock'}).waitFor();await p.getByText('1 products · 0 available units').waitFor();await shot('alerts');
 await p.getByRole('button',{name:'Receive stock',exact:true}).first().click();await p.getByRole('spinbutton',{name:'Quantity'}).fill('7');
 await p.getByRole('dialog').getByRole('button',{name:'Receive stock'}).click();await p.getByText('Stock received and recorded.').waitFor();
 await p.getByRole('button',{name:'Add product'}).click();await p.getByRole('textbox',{name:'Product name'}).fill('Demo Test Item');await p.getByRole('textbox',{name:'SKU'}).fill('TEST-01');await p.getByRole('spinbutton',{name:'Unit price'}).fill('15');await p.getByRole('button',{name:'Create product'}).click();await p.getByText('Product created. Receive stock to make it available.').waitFor();
 await p.reload();await p.getByText('Total products',{exact:true}).waitFor();assert.equal(await p.locator('.metric').first().locator('strong').innerText(),'17');
 await p.setViewportSize({width:390,height:844});await shot('mobile');assert.equal(await p.evaluate(()=>document.documentElement.scrollWidth),390);
 assert.deepEqual(errors,[]);console.log('PASS: dashboard, inventory search, pagination, reservation, confirmation, stock ledger, alerts, restock, product creation, persistence, mobile layout; no page errors');
 } finally {await browser.close();server.close()}
})().catch(e=>{console.error(e);server.close();process.exitCode=1});
