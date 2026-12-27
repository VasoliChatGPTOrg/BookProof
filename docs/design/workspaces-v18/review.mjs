// Regression review for the V18 prototype requested by the owner.
// Run with Node and Playwright. Only the local HTML is served. Screenshots stay outside Git.
import assert from 'node:assert/strict';
import { readFile, mkdir, mkdtemp } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const { chromium } = createRequire(import.meta.url)('playwright');
const html = await readFile(new URL('BookProof-v18.html', import.meta.url), 'utf8');
const output = await mkdtemp(join(tmpdir(), 'bookproof-v18-'));
const workspaces = {
  Reading: ['Reading','Annotations'],
  Edit: ['Format','Insert','Styles','Design','References','EPUB','Review'],
  Compare: ['Compare','Review','Format'],
  Structure: ['Structure','EPUB','Validation'],
  Styles: ['Styles','Design','Format'],
  References: ['References','Insert'],
  Review: ['Review','Validation','Format'],
  Accessibility: ['Validation','Structure'],
  Automation: ['Automation','Validation'],
  Print: ['Page Layout','Typesetting','Preparation','Book Matter','Print Output'],
  Publishing: ['Publishing','EPUB','Validation'],
  'Workspace Designer': ['Workspace']
};
const browser = await chromium.launch({executablePath: process.env.CHROMIUM_PATH});
const errors = [];
try {
  for (const [width,height,theme,os] of [[1680,960,'Light','windows'],[1280,800,'Dark','linux'],[900,690,'Warm Light','mac']]) {
    const page = await browser.newPage({viewport:{width,height},reducedMotion:'reduce'});
    page.setDefaultTimeout(3500);
    page.on('pageerror',err=>errors.push(err.stack));
    await page.route('**/*',route=>{
      if(route.request().resourceType()==='document')return route.fulfill({contentType:'text/html',body:html});
      if(!route.request().url().endsWith('/favicon.ico'))errors.push(route.request().url());
      return route.abort();
    });
    const dir=join(output,String(width));
    await mkdir(dir);
    const snap=async name=>{
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
      await page.screenshot({path:join(dir,name+'.png')});
      assert.deepEqual(errors,[]);
      assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),name);
    };
    const click=selector=>page.locator(selector).first().click();
    const key=combo=>page.keyboard.press(combo);
    const switchTo=async name=>{
      await click('.workspace-picker');
      assert.equal(await page.locator('.switch-list18 button').count(),12);
      await click('.switch-list18 [data-value="'+name+'"]');
      assert.equal(await page.locator('#workspace-current').innerText(),name);
    };
    try {
      await page.goto('http://localhost/bookproof?os='+os+'#reading');
      await page.selectOption('#demo-theme',theme);
      await key('Alt+w');await snap('chooser');await key('Escape');
      for(const [name,tabs] of Object.entries(workspaces)){
        await switchTo(name);
        assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),tabs[0]);
        if(name!=='Workspace Designer')assert.match(await page.locator('.book-strip [aria-selected=true]').innerText(),/\.epub/);
        await snap(name);
        if(width>=1600)for(const tab of ['Home',...tabs,'View']){
          const selector='.tabs [data-tab="'+tab+'"]';
          if(await page.locator(selector).isVisible())await click(selector);
          else{
            await click('.tab-overflow');
            await page.locator('#popup button').filter({hasText:new RegExp('^'+tab+'$')}).first().click();
          }
          assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),tab);
          await snap(name+'-'+tab);
        }
        if(name==='Print'){
          const editor='.book-strip button[aria-pressed]';
          assert.equal(await page.locator(editor).getAttribute('aria-pressed'),'false');
          await click(editor);await snap('print-editor');await click(editor);
        }
      }
      await switchTo('Edit');
      for(const name of ['Table','Image','Footnote','Link','Source']){
        await page.selectOption('#context-select',name);
        assert.equal(await page.locator('.context-tab').innerText(),name);
        assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),name);
        await snap('context-'+name);
      }
      await switchTo('Reading');
      await page.locator('.book-strip [aria-selected=true]').click({button:'right'});
      await snap('book-menu');await key('Escape');
      await key('Control+f');await page.fill('#query18','Emitor');
      await click('[data-scope18="1"]');await click('#keep18');
      await snap('search');await click('#results18 [aria-label="Close results"]');
      await key('Control+k');await page.fill('#query18','Connect AI');await key('Enter');
      assert(await page.isDisabled('#choose18'));
      await click('#agree18');await click('#choose18');await click('#enable18');
      await page.selectOption('#try18','bookmark.start');await click('#run18');
      await snap('consent');await click('#once18');await click('[data-revert18]');
      await click('#activity18 [data-bp="privacy"]');await click('#run18');
      assert.match(await page.locator('#activity18').innerText(),/Blocked/);
      await click('#stop18');await click('#close-log18');
      await click('#contrast18');await key('F6');await snap('contrast');
    } finally {
      await page.screenshot({path:join(dir,'last.png')}).catch(()=>{});
      await page.close();
    }
  }
  assert.deepEqual(errors,[]);
} finally {
  console.log(output,errors);
  await browser.close();
}
