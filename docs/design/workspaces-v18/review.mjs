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
    const audit18=async name=>{
      if(!process.env.AXE_CORE_PATH)return;
      const issues=await page.evaluate(async()=>{
        const audit=await window.axe.run(document,{runOnly:{type:'tag',values:['wcag2a','wcag2aa','wcag21a','wcag21aa']}});
        return audit.violations.map(rule=>[rule.id,rule.nodes.slice(0,4).map(n=>[n.target,n.failureSummary.slice(0,180)])]);
      });
      assert.deepEqual(issues,[],width+' / '+name+' accessibility');
    };
    const snap=async name=>{
      await audit18(name);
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
      // V18 review. Optional local axe-core file keeps the standalone prototype offline.
      if(process.env.AXE_CORE_PATH)await page.addScriptTag({path:process.env.AXE_CORE_PATH});
      // #709. Prototype controls should not permanently reduce the book viewport.
      const tools=page.locator('#review-tools18');
      assert(await tools.isHidden());
      await click('#prototype18');
      // #709. A tooltip from the review strip must leave the toggle above it clickable.
      await audit18('prototype controls');
      await page.locator('#review-tools18 button').first().hover();
      await page.locator('#tip18').waitFor({state:'visible'});
      await click('#prototype18');
      await click('#prototype18');
      await page.selectOption('#demo-theme',theme);
      await page.locator('#demo-theme').focus();
      await key('Escape');
      assert(await tools.isHidden());
      assert.equal(await page.evaluate(()=>document.activeElement.id),'prototype18');
      const books=page.locator('.book-strip [role=tablist]');
      const tabIds=await page.locator('.book-list [role=tab]').evaluateAll(tabs=>tabs.map(tab=>tab.id));
      assert(tabIds.length>1);
      assert.equal(await books.getAttribute('aria-owns'),tabIds.join(' '));
      assert.equal(await books.locator('[data-close-book]').count(),0);
      await page.locator('.book-list [aria-selected=true]').focus();
      await key('ArrowRight');
      assert.equal(await page.locator('.book-list [aria-selected=true]').getAttribute('id'),tabIds[1]);
      await key('ArrowLeft');
      assert.equal(await page.locator('.book-list [aria-selected=true]').getAttribute('id'),tabIds[0]);
      // #709. A right click can switch books and replace the original menu anchor.
      const focusedId=()=>page.evaluate(()=>document.activeElement.id);
      await page.locator('#'+tabIds[1]+' span').click({button:'right'});
      assert.equal(await page.locator('#popup [role=menu]').getAttribute('aria-label'),'Emitor 002.epub');
      await key('Escape');
      assert.equal(await focusedId(),tabIds[1]);
      await key('Shift+F10');
      assert(await page.locator('#popup [data-bp=close]').isVisible());
      await key('Escape');
      assert.equal(await focusedId(),tabIds[1]);
      await page.locator('[data-close-book="1"]').focus();
      await key('Shift+F6');
      assert(await page.evaluate(()=>!!document.activeElement.closest('.ribbon-panel.current')));
      await key('F6');
      assert.equal(await focusedId(),tabIds[1]);
      await key('ArrowLeft');
      assert.equal(await focusedId(),tabIds[0]);
      await key('Alt+w');await snap('chooser');await key('Escape');
      for(const [name,tabs] of Object.entries(workspaces)){
        await switchTo(name);
        assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),tabs[0]);
        if(name!=='Workspace Designer')assert.match(await page.locator('.book-strip [aria-selected=true]').innerText(),/\.epub/);
        // #709. Keep the original document zoom and recover at least one line of vertical space.
        if(name==='Edit'||name==='Print'){
          const area=page.locator(name==='Edit'?'.document-scroll':'.v10-print .v10-scroll').first();
          const heightNow=await area.evaluate(e=>e.clientHeight);
          assert(heightNow>=height-195,name+' viewport '+heightNow);
          assert(await page.locator('.book-list').evaluate(e=>e.scrollWidth<=e.clientWidth+1));
          if(name==='Print')assert(await area.evaluate(e=>e.scrollHeight<=e.clientHeight+1),'Fit spread must show the footer');
        }
        // #709. At 900 × 690 the chapter list previously pushed both footer actions under the status bar.
        if(name==='Reading'){
          const footer=page.locator('.dock-body .bp15-nav-footer');
          assert(await footer.evaluate(f=>f.getBoundingClientRect().bottom<=f.closest('.dock-body').getBoundingClientRect().bottom));
          const lastChapter=page.locator('.dock-body .bp15-tree .bp15-jump').last();
          await lastChapter.focus();
          assert(await lastChapter.evaluate(c=>c.getBoundingClientRect().bottom<=c.closest('.bp15-tree').getBoundingClientRect().bottom+1));
          await page.locator('.dock-body .bp15-tree').evaluate(t=>t.scrollTop=0);
        }
        // #709. At 900 px the ribbon showed Source Serif 4 while the same paragraph inherited Georgia.
        if(name==='Edit'){
          const field=key=>page.locator('.ribbon-panel.current select[aria-label="Font '+key+'"]');
          const inspector=page.locator('#inspect-content');
          const checkFont=async(family,size)=>{
            assert.equal(await field('family').inputValue(),family);
            assert.equal(await field('size').inputValue(),size);
            const values=await inspector.locator('.property-row span:last-child').allTextContents();
            assert.deepEqual(values.slice(1,3),[family,size]);
          };
          const paragraphs=page.locator('#editor-page > p');
          await checkFont('Georgia','17 px');
          await field('family').selectOption('Arial');
          await field('size').selectOption('14 pt');
          await checkFont('Arial','14 pt');
          await click('.inspector-tabs [data-name="CSS"]');
          assert.match(await inspector.innerText(),/font-family: Arial;/);
          await click('.inspector-tabs [data-name="Text"]');
          await paragraphs.nth(1).click();
          await checkFont('Georgia','17 px');
          await field('size').selectOption('10 pt');
          await paragraphs.first().click();
          await click('.tabs [data-tab="Home"]');
          await click('.tabs [data-tab="Format"]');
          await checkFont('Arial','14 pt');
          await click('.ribbon-panel.current [data-action=clear-format]');
          await checkFont('Georgia','17 px');
          await paragraphs.nth(1).click();
          await checkFont('Georgia','10 pt');
          await click('.ribbon-panel.current [data-action=clear-format]');
          await paragraphs.first().click();
        }
        await snap(name);
        for(const tab of ['Home',...tabs,'View']){
          const selector='.tabs [data-tab="'+tab+'"]';
          if(await page.locator(selector).isVisible())await click(selector);
          else{
            await click('.tab-overflow');
            await page.locator('#popup button').filter({hasText:new RegExp('^'+tab+'$')}).first().click();
          }
          assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),tab);
          assert(await page.locator('.tabs .tab.active').evaluate(b=>{
            const r=b.getBoundingClientRect(),nav=b.parentElement.getBoundingClientRect();
            return r.width>0&&r.left>=nav.left-1&&r.right<=nav.right+1;
          }),name+' / '+tab+' must be visible');
          if(width>=1600)await snap(name+'-'+tab);
          else await audit18(name+'-'+tab);
        }
        if(name==='Print'){
          const editor='.book-strip button[aria-pressed]';
          assert(await page.locator('#tip18').isHidden(),'Changing ribbons must not trigger hover help under a stationary pointer');
          assert.equal(await page.locator(editor).getAttribute('aria-pressed'),'false');
          await click(editor);await snap('print-editor');await click(editor);
        }
      }
      await switchTo('Edit');
      for(const name of ['Table','Image','Footnote','Link','Source']){
        await click('#prototype18');
        await page.selectOption('#context-select',name);
        await click('#prototype18');
        assert.equal(await page.locator('.context-tab').innerText(),name);
        assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),name);
        await snap('context-'+name);
        assert(await page.locator('.doc-name').evaluate(el=>!el.offsetWidth||el.parentElement.clientWidth>92));
        if(name==='Table'){
          await page.locator('.context-tab').focus();
          await key('Home');
          assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),'Home');
          await key('End');
          assert.equal(await page.locator('.ribbon-panel.current').getAttribute('data-panel'),name);
        }
      }
      await switchTo('Reading');
      await page.locator('.book-strip [aria-selected=true]').click({button:'right'});
      await snap('book-menu');await key('Escape');
      await page.locator('.bp13-reader-viewport p').first().click({button:'right'});
      assert(await page.locator('#popup [data-bp=bookmark]').isVisible());
      await click('#popup [data-bp=bookmark]');
      await click('.bp15-nav-tabs [data-value=Bookmarks]');
      await page.locator('.bp15-jump').first().click({button:'right'});
      await click('#popup [data-bp=renameMark]');await audit18('bookmark');await page.fill('#markName18','Reading test');
      await click('#markSave18');
      assert.match(await page.locator('.bp15-tree').innerText(),/Reading test/);
      await page.locator('.bp15-jump').first().press('Shift+F10');
      await click('#popup [data-bp=removeMark]');
      assert.doesNotMatch(await page.locator('.bp15-tree').innerText(),/Reading test/);
      await page.locator('.workspace-picker').hover();
      await page.locator('#tip18').waitFor({state:'visible'});
      await key('Escape');
      assert(await page.locator('#tip18').isHidden());
      await key('F1');await audit18('help');await click('#dialog [data-bp=bindings]');
      await page.fill('#key-filter18','Print');await audit18('bindings');
      await click('[data-bind18="go.Print"]');await page.locator('#capture18').press('Control+Shift+U');
      await click('#take18');await click('#apply-keys18');await key('Control+Shift+U');
      assert.equal(await page.locator('#workspace-current').innerText(),'Print');
      await switchTo('Reading');
      await key('Control+f');await page.fill('#query18','Emitor');await audit18('search dialog');
      await click('[data-scope18="1"]');await click('#keep18');
      await snap('search');await click('#results18 [aria-label="Close results"]');
      await key('Control+k');await page.fill('#query18','Connect AI');await key('Enter');
      assert(await page.isDisabled('#choose18'));await audit18('connect');
      await click('#agree18');await click('#choose18');await audit18('choose');await click('#enable18');await audit18('log');
      await page.selectOption('#try18','bookmark.start');await click('#run18');
      // #709. Switching books dismisses an outstanding request in the originating book only.
      await snap('consent');
      assert.equal(await focusedId(),'deny18');
      assert.match(await page.locator('#consent18').innerText(),/Simulation/);
      await key('Control+PageDown');
      assert(await page.locator('#consent18').isHidden());
      assert.equal(await page.locator('#activity18 li').count(),0);
      await key('Control+PageUp');
      assert.match(await page.locator('#activity18 li').innerText(),/Denied/);
      await click('#run18');await key('Escape');
      assert.equal(await focusedId(),'run18');
      assert.equal(await page.locator('#activity18 li').count(),2);
      assert.match(await page.locator('#activity18').innerText(),/Denied/);
      await click('#run18');await click('#once18');await click('[data-revert18]');
      await click('#activity18 [data-bp="privacy"]');await click('#run18');
      assert.match(await page.locator('#activity18').innerText(),/Blocked/);
      await click('#activity18 [data-bp=privacy]');
      await click('#activity18 [data-bp=rights]');await page.fill('#filter18','Bookmark book start');
      await snap('permissions');
      const level='details[data-level="Change"] .level-default18 select';
      await page.selectOption(level,'Never');
      assert.equal(await page.locator(level).inputValue(),'Never');
      await page.selectOption(level,'Ask');
      // #709. Keep the command description expanded and recover focus when the last override disappears.
      const bookmarkRule='[data-rule18="bookmark.start"]';
      await click('.rule18 details summary');
      await page.selectOption(bookmarkRule,'Never');
      assert(await page.locator('.rule18 details').evaluate(el=>el.open));
      await click('#changed18');
      await page.focus(bookmarkRule);
      await page.selectOption(bookmarkRule,'');
      assert.equal(await focusedId(),'changed18');
      assert.equal(await page.locator('.rule18').count(),0);
      await key('Space');
      await page.selectOption(bookmarkRule,'Never');await click('#accept18');
      await click('#run18');assert.match(await page.locator('#activity18').innerText(),/Denied by policy/);
      const activeBook=()=>page.locator('.book-strip [aria-selected=true]').innerText();
      const original=await activeBook();
      await key('Control+PageDown');assert.notEqual(await activeBook(),original);
      assert.doesNotMatch(await page.locator('#activity18').innerText(),/Denied by policy/);
      await key('Control+PageUp');assert.equal(await activeBook(),original);
      assert.match(await page.locator('#activity18').innerText(),/Denied by policy/);
      // #709. A grant must never follow a user from one simulated program to another.
      await click('#stop18');
      await click('#activity18 [data-bp=rights]');
      await snap('permission-program');
      await click('[data-program18="Codex"]');
      await page.fill('#filter18','Bookmark book start');
      assert.equal(await page.inputValue('[data-rule18="bookmark.start"]'),'');
      await click('#accept18');
      assert(await page.locator('#agent18').isHidden());
      const connectProgram=async name=>{
        await click('#activity18 [data-bp=ai]');
        await click('#agree18');await click('#choose18');
        await page.selectOption('#program18',name);await click('#enable18');
        await page.selectOption('#try18','bookmark.start');
      };
      await connectProgram('Codex');
      await click('#run18');await click('#always18');await click('[data-revert18]');
      await click('#activity18 [data-bp=privacy]');await click('#stop18');
      await connectProgram('Cursor');
      await click('#run18');
      assert.match(await page.locator('#activity18 li').first().innerText(),/Cursor.*Blocked/s);
      await click('#activity18 [data-bp=privacy]');await click('#run18');
      assert.equal(await focusedId(),'deny18');
      await click('#deny18');await click('#stop18');
      await connectProgram('Codex');
      assert.match(await page.locator('#try18 option:checked').innerText(),/Allow/);
      await click('#stop18');await click('#close-log18');
      // #709. Close an inactive book through its menu and reopen it from the sample library.
      await page.locator('#'+tabIds[2]).click({button:'right'});
      await click('#popup [data-bp=close]');
      assert.equal(await page.locator('.book-list [role=tab]').count(),tabIds.length-1);
      assert.equal(await focusedId(),tabIds[1]);
      await click('#open-book');
      await click('#popup [data-name="Emitor 003"]');
      assert.equal(await activeBook(),'Emitor 003.epub');
      assert.equal(await page.locator('.book-list [role=tab]').count(),tabIds.length);
      await click('#prototype18');await click('#contrast18');await click('#prototype18');await key('F6');await snap('contrast');
      // #709. A source draft, backwards selection and scroll belong to one book.
      await switchTo('Edit');
      await click('[data-side=editor][data-mode=Code]');
      const code=page.locator('#source-text');
      const draft='Unapplied source draft\n'.repeat(100);
      await code.fill(draft);
      await code.evaluate(t=>{t.setSelectionRange(12,19,'backward');t.scrollTop=100});
      const position=()=>code.evaluate(t=>[t.selectionStart,t.selectionEnd,t.selectionDirection,t.scrollTop]);
      const saved=await position();
      assert(saved[3]>0);
      await key('Control+PageDown');
      assert.doesNotMatch(await code.inputValue(),/Unapplied source draft/);
      await key('Control+PageUp');
      assert.equal(await code.inputValue(),draft);
      assert.deepEqual(await position(),saved);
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
