const fs=require('node:fs');
const path=require('node:path');
const root=path.resolve(__dirname,'../dist/browser');
const file=path.join(root,'index.html');
let html=fs.readFileSync(file,'utf8');
if(!html.includes('data-demo="true"'))html=html.replace('<html lang="en"','<html lang="en" data-demo="true"');
fs.writeFileSync(file,html);
const license=path.resolve(root,'../3rdpartylicenses.txt');
if(fs.existsSync(license))fs.copyFileSync(license,path.join(root,'3rdpartylicenses.txt'));
// Portable copy: identical Angular bundle, inline assets, no API access in demo mode.
html=html.replace(/<link rel="stylesheet" href="styles.css"[^>]*>/g,'').replace(/<noscript><link[^>]*><\/noscript>/g,'');
html=html.replace('</head>','<style>'+fs.readFileSync(path.join(root,'styles.css'),'utf8')+'</style></head>');
for(const name of ['polyfills.js','main.js']){
 const script=fs.readFileSync(path.join(root,name),'utf8').replace(/<\/script/gi,'<\\/script');
 html=html.replace('<script src="'+name+'" type="module"></script>',()=>'<script type="module">'+script+'</script>');
}
if(fs.existsSync(license))html+='\n<!-- THIRD-PARTY LICENSES\n'+fs.readFileSync(license,'utf8').replace(/-->/g,'-- >')+'\n-->\n';
fs.writeFileSync(path.resolve(root,'../StockFlow-Demo.html'),html);
