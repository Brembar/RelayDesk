// Test only. Run with Node.js from the export folder. No Photoshop or user files.
const fs = require("fs");
const vm = require("vm");
const assert = require("assert");
const script = fs.readFileSync("Photoshop.jsx", "utf8");
const title = 'Sample "quote" λ.psd';
const app = { documents: [1], activeDocument: {name:title, width:{as:()=>720},height:{as:()=>360},layers:[1,2]} };
let text = "";
const mock = { name:"test.relay.json",exists:false,open:()=>true,write:data=>{text=data;return true;}, close:()=>{} };
const env = {app,confirm:()=>true,File:{saveDialog:()=>mock},alert:x=>{throw Error(x)}};
vm.runInNewContext(script,env);
assert.deepStrictEqual(JSON.parse(text),{app:"Photoshop",title,summary:"Document layout",items:["720 x 360 px","2 top-level layers"]});
text = "";
env.confirm=()=>false;
vm.runInNewContext(script,env);
assert.strictEqual(text,"");
console.log("PASS    Photoshop mock metadata and cancelled export");
