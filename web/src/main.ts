import { Component, inject, signal } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { HttpClient, HttpInterceptorFn, provideHttpClient, withInterceptors } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { CommonModule } from '@angular/common';
import { DataService, Dashboard, Product, Order, Movement, Page, NewProduct } from './data';

const auth: HttpInterceptorFn = (req,next)=>{const token=sessionStorage.getItem('stockflow-token');return next(token?req.clone({setHeaders:{Authorization:'Bearer '+token}}):req)};
type View='Overview'|'Inventory'|'Orders'|'Stock history'|'Low stock';
const links:{name:View;icon:string}[]=[{name:'Overview',icon:'▥'},{name:'Inventory',icon:'▦'},{name:'Orders',icon:'▤'},{name:'Stock history',icon:'↔'},{name:'Low stock',icon:'⚑'}];
const empty=<T>():Page<T>=>({items:[],total:0,page:1,pageSize:8});
@Component({
 selector:'app-root',standalone:true,imports:[FormsModule,CommonModule],templateUrl:'./app.html'
})
class App {
 private data=inject(DataService);
 logged=signal(!!this.data.token); demo=signal(false); admin=signal(this.data.admin);
 readonly demoOnly=document.documentElement.dataset['demo']==='true';
 view=signal<View>('Overview'); nav=links; mobile=false; loading=signal(false); busy=signal(false); error=signal(''); notice=signal('');
 dashboard=signal<Dashboard|null>(null); products=signal<Page<Product>>(empty()); orders=signal<Page<Order>>(empty()); movements=signal<Page<Movement>>(empty()); out=signal<Page<Product>>(empty()); low=signal<Page<Product>>(empty());
 email=''; password=''; register=false; search=''; stock=''; status=''; reason=''; productId=0; movementProduct=0; movementProducts:Product[]=[]; page=1;
 modal=signal<'add'|'receive'|'order'|null>(null); selected:Product|null=null; draft:NewProduct={sku:'',name:'',price:0}; quantity=1; private keys=new Map<string,string>(); private requestId=0;
 constructor(){if(this.demoOnly||new URLSearchParams(location.search).get('demo')==='1')this.startDemo();else if(this.logged())this.refresh()}
 get user(){return this.demo()?'Demo workspace':this.data.email||'Your workspace'}
 get today(){return new Intl.DateTimeFormat('en',{weekday:'long',month:'short',day:'numeric'}).format(new Date())}
 get pageInfo(){return this.view()==='Inventory'?this.products():this.view()==='Orders'?this.orders():this.movements()}
 get totalPages(){return Math.max(1,Math.ceil(this.pageInfo.total/this.pageInfo.pageSize))}
 get rangeStart(){return this.pageInfo.total?(this.pageInfo.page-1)*this.pageInfo.pageSize+1:0}
 get rangeEnd(){return Math.min(this.pageInfo.total,this.pageInfo.page*this.pageInfo.pageSize)}
 get chartMax(){return Math.max(1,...(this.dashboard()?.activity.map(d=>d.count)||[]))}
 get totalOrders(){const d=this.dashboard();return d?d.pending+d.confirmed+d.cancelled:0}
 get navItems(){return this.nav.filter(n=>n.name!=='Stock history'||this.admin())}
 percent(n:number){return this.totalOrders?100*n/this.totalOrders:0}
 money(n:number){return new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'}).format(n)}
 statusText(n:number){return ['Pending','Confirmed','Cancelled'][n]||'Unknown'}
 statusClass(n:number){return ['pending','confirmed','cancelled'][n]||''}
 stockText(p:Product){return p.available===0?'Out of stock':p.available<=5?'Low stock':'In stock'}
 stockClass(p:Product){return p.available===0?'cancelled':p.available<=5?'pending':'confirmed'}
 orderName(o:Order){return o.lines.map(l=>l.quantity+' × '+(l.product?.name||'SKU #'+l.productId)).join(', ')}
 orderTotal(o:Order){return o.lines.reduce((a,l)=>a+l.quantity*l.unitPrice,0)}
 signed(n:number){return n>0?'+'+n:String(n)}
 date(value:string){return new Intl.DateTimeFormat('en',{month:'short',day:'numeric',hour:'numeric',minute:'2-digit'}).format(new Date(/Z$|[+-]\d{2}:\d{2}$/.test(value)?value:value+'Z'))}
 day(value:string){return new Intl.DateTimeFormat('en',{weekday:'short',timeZone:'UTC'}).format(new Date(value+'T00:00:00Z'))}
 async login(){this.error.set('');this.busy.set(true);try{await this.data.login(this.email,this.password,this.register);this.logged.set(true);this.admin.set(this.data.admin);this.password='';await this.open('Overview')}catch(e){this.fail(e)}finally{this.busy.set(false)}}
 startDemo(){this.data.enterDemo();this.demo.set(true);this.logged.set(true);this.admin.set(true);this.open('Overview')}
 logout(){this.requestId++;this.data.exit();this.demo.set(false);this.logged.set(false);this.admin.set(false);this.dashboard.set(null);this.error.set('');this.notice.set('');this.keys.clear();if(new URLSearchParams(location.search).has('demo'))history.replaceState(null,'',location.pathname)}
 resetDemo(){if(!confirm('Reset this browser’s demo inventory and orders?'))return;this.keys.clear();this.data.resetDemo();this.notice.set('Demo data reset.');this.refresh()}
 fail(e:any){if(e?.status===401&&this.logged()&&!this.demo()){this.logout();this.error.set('Session expired. Please sign in again.');return}this.error.set(e?.error?.detail|| (typeof e?.error==='string'?e.error:null)||e?.message||'Request failed. Please try again.')}
 async open(v:View){this.view.set(v);this.mobile=false;this.search='';this.stock='';this.status='';this.reason='';this.movementProduct=0;this.page=1;this.notice.set('');await this.refresh()}
 async refresh(){const id=++this.requestId;const v=this.view();this.loading.set(true);this.error.set('');try{
  if(v==='Overview'){const x=await this.data.dashboard();if(id===this.requestId)this.dashboard.set(x)}
  if(v==='Inventory'){const x=await this.data.products(this.search,this.stock,this.page);if(id===this.requestId){this.products.set(x);this.page=x.page}}
  if(v==='Orders'){const x=await this.data.orders(this.search,this.status,this.page);if(id===this.requestId){this.orders.set(x);this.page=x.page}}
  if(v==='Stock history'){const [x,p]=await Promise.all([this.data.movements(this.reason,this.movementProduct,this.page),this.data.products('','',1,100)]);if(id===this.requestId){this.movements.set(x);this.page=x.page;this.movementProducts=p.items}}
  if(v==='Low stock'){const [a,b]=await Promise.all([this.data.products(this.search,'low',this.page),this.data.products(this.search,'out',this.productId||1)]);if(id===this.requestId){this.low.set(a);this.out.set(b);this.page=a.page;this.productId=b.page}}
 }catch(e){if(id===this.requestId)this.fail(e)}finally{if(id===this.requestId)this.loading.set(false)}}
 filter(){this.page=1;this.productId=1;this.refresh()}
 paginate(n:number){this.page=n;this.refresh()}
 alertPage(n:number,out:boolean){if(out)this.productId=n;else this.page=n;this.refresh()}
 show(kind:'add'|'receive'|'order',p?:Product){this.modal.set(kind);this.selected=p||null;this.quantity=1;this.draft={sku:'',name:'',price:0};this.error.set('');this.notice.set('')}
 close(){if(!this.busy())this.modal.set(null)}
 async submit(){const kind=this.modal();if(!kind)return;this.busy.set(true);this.error.set('');try{
  if(kind==='add'){await this.data.add(this.draft);this.notice.set('Product created. Receive stock to make it available.')}
  if(kind==='receive'&&this.selected){await this.data.receive(this.selected,this.quantity);this.notice.set('Stock received and recorded.')}
  if(kind==='order'&&this.selected){const k=this.selected.id+':'+this.quantity;const key=this.keys.get(k)||(crypto.randomUUID?.()||Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,'0')).join(''));this.keys.set(k,key);await this.data.order(this.selected,this.quantity,key);this.keys.delete(k);this.notice.set('Order created. Stock reserved for 15 minutes.')}
  this.modal.set(null);await this.refresh();if(this.view()!=='Overview')this.dashboard.set(await this.data.dashboard())
 }catch(e){this.fail(e)}finally{this.busy.set(false)}}
 async act(o:Order,action:'confirm'|'cancel'){if(!confirm((action==='confirm'?'Confirm':'Cancel')+' order #'+o.id+'?'))return;this.busy.set(true);this.error.set('');try{await this.data.act(o,action);this.notice.set(action==='confirm'?'Order confirmed and stock updated.':'Order cancelled and stock released.');await this.refresh();if(this.view()!=='Overview')this.dashboard.set(await this.data.dashboard())}catch(e){this.fail(e)}finally{this.busy.set(false)}}
}
bootstrapApplication(App,{providers:[provideHttpClient(withInterceptors([auth]))]});
