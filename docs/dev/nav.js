// The version these pages describe. The tests check that it is the mod's own.
const VERSION='0.1.13';
{
const here=location.pathname.split('/').pop()||'index.html';
const nav=document.createElement('nav');
nav.innerHTML=`<div>${[['index.html','Overview'],['guessing.html','Guessing'],['requests.html','Requests'],['changes.html','Changes']].map(([u,n])=>`<a href="${u}"${u===here?' aria-current="page"':''}>${n}</a>`).join('')}<a href="https://github.com/Peregrine7/NO-TaskBoard">GitHub</a></div><a class="v" href="changes.html">Version ${VERSION}</a>`;
document.body.prepend(nav);
}
