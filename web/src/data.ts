import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

export interface Product { id: number; sku: string; name: string; price: number; onHand: number; reserved: number; available: number }
export interface Line { productId: number; quantity: number; unitPrice: number; product?: Product }
export interface Order { id: number; userId: number; status: number; createdAt: string; expiresAt: string; lines: Line[] }
export interface Movement { id: number; productId: number; product?: Product; onHandDelta: number; reservedDelta: number; reason: string; at: string }
export interface Page<T> {items:T[]; total:number; page:number; pageSize:number}
export interface Dashboard {totalProducts:number; available:number; reserved:number; lowStock:number; pending:number; confirmed:number; cancelled:number; activity:{date:string;count:number}[]; recent:Order[]; alerts:Product[]}
export type NewProduct = Pick<Product,'sku'|'name'|'price'>;
type State = {products:Product[]; orders:Order[]; movements:Movement[]; orderKeys:Record<string,number>};
const DEMO_KEY = 'stockflow-demo-v2';
const dateAt=(days:number,hour=10)=>{const d=new Date();d.setUTCDate(d.getUTCDate()+days);d.setUTCHours(hour,0,0,0);return d.toISOString()};
const day=(days:number)=>dateAt(days).slice(0,10);
const available=(p:Product)=>p.onHand-p.reserved;
function seed():State {
 const rows:[string,string,number,number][]=[
 ['SF-1001','Wireless Keyboard',79,88],['SF-1002','Precision Mouse',45,120],['SF-1003','USB-C Hub',69,24],['SF-1004','Studio Headphones',129,7],['SF-1005','Laptop Stand',56,48],['SF-1006','USB-C Cable',19,150],['SF-1007','27-inch Monitor',289,19],['SF-1008','HD Webcam',89,5],['SF-1009','Desk Lamp',39,34],['SF-1010','Portable SSD',119,45],['SF-1011','Monitor Arm',85,0],['SF-1012','Travel Adapter',24,62],['SF-1013','Desk Mat',28,49],['SF-1014','Power Station',149,4],['SF-1015','Laptop Sleeve',35,65],['SF-1016','Bluetooth Speaker',95,27]
 ];
 const products=rows.map(([sku,name,price,onHand],i)=>({id:i+1,sku,name,price,onHand,reserved:0,available:onHand}));
 const orders:Order[]=[];
 const movements:Movement[]=[];
 const move=(p:Product,onHandDelta:number,reservedDelta:number,reason:string,at:string)=>movements.push({id:movements.length+1,productId:p.id,onHandDelta,reservedDelta,reason,at});
 for(const p of products) move(p,p.onHand,0,'Receive',dateAt(-8));
 for(let i=0;i<24;i++){
   const p=products[[0,1,2,4,5,6,8,9,11,12,14,15][i%12]];
   const quantity=i%3+1, status=i>=19?0:(i%7===3?2:1);
   const createdAt=status===0?new Date(Date.now()-(24-i)*60000).toISOString():dateAt(-6+Math.floor(i/4));
   const expiresAt=new Date(new Date(createdAt).getTime()+15*60000).toISOString();
   if(status===0){p.reserved+=quantity;move(p,0,quantity,'Reserve',createdAt)}
   else {move(p,0,quantity,'Reserve',createdAt); if(status===1){p.onHand-=quantity;move(p,-quantity,-quantity,'Ship',createdAt)}else move(p,0,-quantity,'Cancel',createdAt)}
   p.available=available(p);
   orders.push({id:1001+i,userId:1,status,createdAt,expiresAt,lines:[{productId:p.id,quantity,unitPrice:p.price}]});
 }
 return {products,orders,movements,orderKeys:{}};
}
function page<T>(items:T[], n:number, size:number):Page<T>{const current=Math.max(1,Math.min(n,Math.ceil(items.length/size)||1));return {items:items.slice((current-1)*size,current*size),total:items.length,page:current,pageSize:size};}
@Injectable({providedIn:'root'})
export class DataService {
 private http=inject(HttpClient);
 private state:State|null=null;
 demo=false;
 get token(){return sessionStorage.getItem('stockflow-token')}
 get email(){return sessionStorage.getItem('stockflow-email')||''}
 get admin(){ if(this.demo)return true;try{const part=this.token!.split('.')[1].replace(/-/g,'+').replace(/_/g,'/');const c=JSON.parse(atob(part));return (c['http://schemas.microsoft.com/ws/2008/06/identity/claims/role']??c.role)==='Admin'}catch{return false}}
 enterDemo(){this.demo=true;try{this.state=JSON.parse(localStorage.getItem(DEMO_KEY)||'null')||seed()}catch{this.state=seed()}this.expire();this.save()}
 resetDemo(){this.state=seed();this.save()}
 exit(){this.demo=false;this.state=null;sessionStorage.removeItem('stockflow-token');sessionStorage.removeItem('stockflow-email')}
 private save(){try{localStorage.setItem(DEMO_KEY,JSON.stringify(this.state))}catch{/* preview still works in memory */}}
 private get st(){if(!this.state)throw Error('Demo is not active');return this.state}
 private move(p:Product,onHandDelta:number,reservedDelta:number,reason:string){p.available=available(p);this.st.movements.push({id:Date.now()+this.st.movements.length,productId:p.id,onHandDelta,reservedDelta,reason,at:new Date().toISOString()})}
 private expire(){for(const o of this.st.orders.filter(o=>o.status===0&&new Date(o.expiresAt).getTime()<=Date.now()))this.changeDemo(o,false,'Expired')}
 private attach(o:Order):Order{return {...o,lines:o.lines.map(l=>({...l,product:this.st.products.find(p=>p.id===l.productId)}))}}
 private params(args:Record<string,string|number>){let p=new HttpParams();for(const [k,v] of Object.entries(args))if(v!=='')p=p.set(k,v);return p}
 private get<T>(path:string,args:Record<string,string|number>={}){return firstValueFrom(this.http.get<T>('/api/'+path,{params:this.params(args)}))}
 private post<T>(path:string,body:unknown,headers?:HttpHeaders){return firstValueFrom(this.http.post<T>('/api/'+path,body,{headers}))}
 async login(email:string,password:string,register=false){if(register)await this.post('auth/register',{email,password});const r=await this.post<{token:string}>('auth/login',{email,password});sessionStorage.setItem('stockflow-token',r.token);sessionStorage.setItem('stockflow-email',email)}
 async dashboard():Promise<Dashboard>{
   if(!this.demo)return this.get('dashboard');
   this.expire(); const {products,orders}=this.st;
   return {totalProducts:products.length,available:products.reduce((s,p)=>s+p.available,0),reserved:products.reduce((s,p)=>s+p.reserved,0),lowStock:products.filter(p=>p.available<=5).length,pending:orders.filter(o=>o.status===0).length,confirmed:orders.filter(o=>o.status===1).length,cancelled:orders.filter(o=>o.status===2).length,activity:Array.from({length:7},(_,i)=>({date:day(i-6),count:orders.filter(o=>o.createdAt.slice(0,10)===day(i-6)).length})),recent:[...orders].reverse().slice(0,5).map(o=>this.attach(o)),alerts:products.filter(p=>p.available<=5).sort((a,b)=>a.available-b.available).slice(0,5)}
 }
 async products(search:string,stock:string,n:number,size=8):Promise<Page<Product>>{
   if(!this.demo)return this.get('products',{search,stock,page:n,pageSize:size});
   this.expire(); const q=search.trim().toLowerCase();return page(this.st.products.filter(p=>(!q||(p.name+' '+p.sku).toLowerCase().includes(q))&&(!stock||(stock==='low'?p.available>0&&p.available<=5:stock==='out'?p.available===0:p.available>5))).sort((a,b)=>a.name.localeCompare(b.name)),n,size)
 }
 async orders(search:string,status:string,n:number,size=8):Promise<Page<Order>>{
   if(!this.demo)return this.get('orders',{search,status,page:n,pageSize:size});
   this.expire();const q=search.trim().toLowerCase();return page([...this.st.orders].reverse().map(o=>this.attach(o)).filter(o=>(!status||['Pending','Confirmed','Cancelled'][o.status]===status)&&(!q||String(o.id)===q||o.lines.some(l=>(l.product?.name+' '+l.product?.sku).toLowerCase().includes(q)))),n,size)
 }
 async movements(reason:string,productId:number,n:number,size=8):Promise<Page<Movement>>{
   if(!this.demo)return this.get('movements',{reason,productId:productId||'',page:n,pageSize:size});
   this.expire();return page([...this.st.movements].reverse().filter(m=>(!reason||m.reason===reason)&&(!productId||m.productId===productId)).map(m=>({...m,product:this.st.products.find(p=>p.id===m.productId)})),n,size)
 }
 async add(n:NewProduct){if(!this.demo)return this.post('products',n);if(!n.name.trim()||!n.sku.trim()||!Number.isFinite(n.price)||n.price<0)throw Error('Enter a name, SKU and valid price');if(this.st.products.some(p=>p.sku.toLowerCase()===n.sku.toLowerCase()))throw Error('SKU already exists');this.st.products.push({...n,id:Math.max(0,...this.st.products.map(p=>p.id))+1,onHand:0,reserved:0,available:0});this.save()}
 async receive(p:Product,quantity:number){if(!this.demo)return this.post('products/'+p.id+'/receive',{quantity});const item=this.st.products.find(x=>x.id===p.id)!;this.positive(quantity);if(quantity>2147483647-item.onHand)throw Error("Stock quantity is too large");item.onHand+=quantity;this.move(item,quantity,0,'Receive');this.save()}
 private positive(n:number){if(!Number.isSafeInteger(n)||n<1||n>2147483647)throw Error('Quantity must be a positive whole number')}
 async order(p:Product,quantity:number,key:string){if(!this.demo)return this.post('orders',{lines:[{productId:p.id,quantity}]},new HttpHeaders({'Idempotency-Key':key}));this.expire();this.positive(quantity);if(this.st.orderKeys[key])return;const item=this.st.products.find(x=>x.id===p.id)!;if(item.available<quantity)throw Error('Insufficient available stock');item.reserved+=quantity;this.move(item,0,quantity,'Reserve');const id=Math.max(1000,...this.st.orders.map(o=>o.id))+1;this.st.orders.push({id,userId:1,status:0,createdAt:new Date().toISOString(),expiresAt:new Date(Date.now()+15*60000).toISOString(),lines:[{productId:p.id,quantity,unitPrice:p.price}]});this.st.orderKeys[key]=id;this.save()}
 private changeDemo(o:Order,ship:boolean,reason:string){if(o.status!==0)throw Error('Order is no longer pending');o.status=ship?1:2;for(const l of o.lines){const p=this.st.products.find(p=>p.id===l.productId)!;p.reserved-=l.quantity;if(ship)p.onHand-=l.quantity;this.move(p,ship?-l.quantity:0,-l.quantity,reason)}this.save()}
 async act(o:Order,action:'confirm'|'cancel'){if(!this.demo)return this.post('orders/'+o.id+'/'+action,{});this.expire();this.changeDemo(this.st.orders.find(x=>x.id===o.id)!,action==='confirm',action==='confirm'?'Ship':'Cancel')}
}
