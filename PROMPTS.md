# Prompt สำหรับใช้ตอนเปิดคอม

ทุกขั้นในไฟล์นี้ต้องทำ**บนคอม** ใน Claude Code ที่รันบนเครื่องเอง จะเปิดใน terminal (พิมพ์ `claude`) หรือในแอป Claude Desktop แท็บ Code ก็ได้

ใช้ cloud session ไม่ได้ เพราะต้องเข้าโฟลเดอร์ซ่อน `~/.claude` กับ `~/.claude-mem` ซึ่ง cloud session เข้าไม่ถึง

**วิธีใช้**: คัดลอก prompt ทีละอัน (มีปุ่ม copy ที่มุมขวาบนของแต่ละกล่องบน GitHub) วางลงใน Claude Code แล้วทำจนจบขั้นนั้น จากนั้นค่อยเปิด session ใหม่สำหรับ prompt ถัดไป

| ลำดับ | Prompt | สถานะ |
|---|---|---|
| 1 | เช็กเครื่อง + สำรองข้อมูล | ✅ เสร็จ 18 ธ.ค. |
| 2 | แก้ claude-mem | ✅ เสร็จ (ลง Bun) |
| 3 | ลง plugin ทีละรอบ | ✅ ลงรวดเดียวแล้ว เหลือรอบปิดตัวที่ไม่ใช้ |
| 4 | AI free token | ✅ Ollama พร้อม · เหลือ NVIDIA key |
| – | จัดหน้า Desktop | **พักไว้** จะทำด้วยกันทีหลัง |
| 5 | แอปแมวเดินเล่น | ทำทีหลัง |

---

## 1. เช็กเครื่อง + สำรองข้อมูล

```text
ผมใช้ Windows 11, RAM 32 GB DDR5 กำลังจะแก้ claude-mem และลง plugin ของ Claude Code เพิ่ม ขั้นแรกช่วยเช็กเครื่องและสำรองข้อมูลก่อน

กติกาของขั้นนี้: ห้ามแก้ ห้ามลบ ห้ามติดตั้งอะไร ทำได้แค่อ่าน และ copy ไปเก็บสำรอง

1. เช็กแล้วสรุปเป็นตาราง: เวอร์ชัน Windows, Node.js, npm, Bun (ถ้ามี), Claude Code, Git, พื้นที่ว่างของแต่ละไดรฟ์, รุ่นการ์ดจอและขนาด VRAM
2. บอกว่า Node.js ผ่านเกณฑ์ของ claude-mem ไหม (ต้องเป็น 20.19 ขึ้นไปในสาย 20 หรือ 22.12 ขึ้นไป)
3. สำรองไปที่ D:\Backups\claude-<วันที่วันนี้>\ (ไดรฟ์ C: เหลือที่น้อย)
   - %USERPROFILE%\.claude\ ทั้งโฟลเดอร์
   - %USERPROFILE%\.claude-mem\ ทั้งโฟลเดอร์ (ในนั้นมี claude-mem.db ที่เก็บความจำทั้งหมด)
   ใช้ copy เท่านั้น ห้าม move แล้วเทียบจำนวนไฟล์และขนาดรวมของต้นทางกับปลายทางว่าตรงกัน
4. ยังไม่ต้องสำรองหรือแตะหน้า Desktop งานนั้นพักไว้ก่อน
5. สรุปผล และบอกว่ามีอะไรต้องแก้ก่อนไปขั้นถัดไปไหม เช่น Node.js เก่าเกิน
```

---

## 2. แก้ claude-mem

```text
ช่วยแก้ claude-mem (github.com/thedotmack/claude-mem) ที่ผมติดตั้งไว้แล้วแต่ใช้งานมีปัญหา ผมใช้ Windows 11 และสำรอง .claude กับ .claude-mem ไว้แล้วที่ %USERPROFILE%\Backups\

ข้อมูลที่รู้แล้ว (จาก README เมื่อ ธ.ค. 2026 ให้อ่าน README ล่าสุดซ้ำอีกรอบก่อนลงมือ):
- ต้องใช้ Node.js 20.19+ หรือ 22.12+ และ Bun (ตัวติดตั้งจะลง Bun ให้เองถ้ายังไม่มี)
- วิธีติดตั้งที่ถูกมี 2 แบบ: `npx claude-mem install` หรือ `/plugin marketplace add thedotmack/claude-mem` ตามด้วย `/plugin install claude-mem`
- `npm install -g claude-mem` ลงแค่ library ไม่ได้ลง hooks กับ worker อาการคือติดตั้งแล้วแต่ไม่จำอะไรเลย
- ตัวเรียกใช้บน Windows อยู่ที่ %LOCALAPPDATA%\claude-mem\bin\claude-mem.exe ต้องเปิด terminal ใหม่หลังติดตั้ง
- ไฟล์ตั้งค่า: ~/.claude-mem/settings.json · ฐานข้อมูล: ~/.claude-mem/claude-mem.db
- ผลเช็กเมื่อ 18 ธ.ค.: ติดตั้งถูกวิธีแล้ว แต่เครื่องไม่มี Bun worker จึงเปิดไม่ขึ้น และยังไม่เคยมี claude-mem.db ทางแก้ที่น่าจะใช่คือลง Bun จากแหล่งทางการ (bun.sh หรือ winget Oven-sh.Bun) แล้วเปิด Claude Code ใหม่
- settings.json อาจมี API key ห้ามเปิดโชว์ในแชท

ขั้นตอน:
1. ถามผมก่อนว่าเจออาการอะไร และติดตั้งด้วยวิธีไหน ถ้าผมจำไม่ได้ให้หาจากเครื่องเอง
2. วินิจฉัยแบบอ่านอย่างเดียว: node -v, npx claude-mem doctor, npx claude-mem status, ดูว่ามี claude-mem ลงแบบ global ใน npm ไหม, ดู plugin ที่ลงใน Claude Code, ดู log ล่าสุด, และเปิดหน้า worker (http://localhost:<พอร์ต>/) ดูว่ามีข้อมูลบันทึกเข้ามาไหม
3. สรุปสาเหตุที่น่าจะเป็นพร้อมหลักฐาน แล้วเสนอวิธีแก้ **รอผมตอบตกลงก่อนจึงลงมือแก้**
4. ก่อนถอนหรือติดตั้งใหม่ ให้ copy claude-mem.db ไปเก็บสำรองอีกรอบ ห้ามลบฐานข้อมูลเด็ดขาด
5. แก้เสร็จแล้วทดสอบ: ให้ผมเปิด session ใหม่ ทำงานสั้น ๆ แล้วเช็กว่ามีบันทึกเข้า claude-mem จริง
6. ถ้ายังไม่หาย ดูใน npx claude-mem --help ว่ามีคำสั่งซ่อมไหม ถ้าไม่มีให้ช่วยร่าง bug report
ถ้าต้องใช้คำสั่ง /plugin ให้บอกผมพิมพ์เองทีละบรรทัด
```

---

## 3. ลง plugin ทีละรอบ

```text
ช่วยติดตั้ง plugin และ skill ของ Claude Code ให้ผมทีละรอบ (Windows 11) claude-mem แก้เสร็จแล้ว

กติกา:
- ทำทีละรอบตามรายการข้างล่าง จบรอบแล้วหยุด รอผมสั่งรอบถัดไป
- ก่อนเริ่มแต่ละรอบ copy %USERPROFILE%\.claude\ ไปที่ %USERPROFILE%\Backups\claude-plugins-<วันที่>-รอบ<เลขรอบ>\
- ก่อนลงแต่ละตัว อ่าน README ล่าสุดใน repo เพื่อหาวิธีติดตั้งที่ถูก (plugin marketplace, copy skill เข้า ~/.claude/skills หรือ npm) และตรวจว่ามี hooks, MCP server หรือสคริปต์ที่รันคำสั่งบนเครื่องไหม
- สรุปเป็นตาราง: ชื่อ, วิธีลง, มี hooks ไหม, ขอสิทธิ์อะไร, ความเสี่ยง แล้ว**รอผมตกลง**ก่อนลง
- ถ้าต้องใช้คำสั่ง /plugin ให้บอกผมพิมพ์เองทีละบรรทัด
- ห้ามเขียน API key ลงไฟล์ และห้ามขอให้ผมแปะ key ในแชท
- จบรอบแล้วให้ผมเปิด session ใหม่ แล้วเช็กว่า /context ใหญ่ขึ้นแค่ไหน เริ่มช้าลงไหม และมี error จาก hooks ไหม ถ้ามีปัญหาให้ปิดตัวที่เพิ่งลงทีละตัวเพื่อหาต้นเหตุ

ของที่มีอยู่แล้ว (เช็กเมื่อ 18 ธ.ค.): plugin 25 ตัวเปิดอยู่ทั้งหมด รวม superpowers, agent-skills, ui-ux-pro-max, playwright และน่าจะมี marketingskills ใน ~/.claude/skills แล้ว ให้ข้ามตัวที่มีแล้ว และเริ่มจาก "รอบ 0": ดู /context แล้วเสนอว่าควรปิดตัวไหนที่ไม่ได้ใช้

รายการ (ทุก repo ตรวจแล้วว่ามีจริงเมื่อ ธ.ค. 2026):
รอบ 1 พื้นฐาน: anthropics/skills, forrestchang/andrej-karpathy-skills, blader/humanizer
รอบ 2 ประหยัด token: JuliusBrussee/caveman (เช็กก่อนว่าส่วน plugin ยังมีอยู่ไหม เพราะ README ตอนนี้โปรโมตแอปแยก), chopratejas/headroom (ข้อมูลทุกอย่างจะวิ่งผ่านตัวมันก่อนถึงโมเดล อธิบายให้ผมเข้าใจก่อนลง)
รอบ 3 workflow: 7 ตัวนี้ทับซ้อนกัน ลงทีละตัวและเปิดใช้ทีละตัว เริ่มจาก obra/superpowers ใช้สักพักแล้วค่อยลองตัวอื่น: gsd-build/get-shit-done, bmad-code-org/BMAD-METHOD, garrytan/gstack, affaan-m/everything-claude-code (ใหญ่มาก), mattpocock/skills, addyosmani/agent-skills
รอบ 4 ค้นคว้า: safishamsi/graphify, Lum1104/Understand-Anything, mvanhorn/last30days-skill, Panniantong/Agent-Reach, santifer/career-ops
รอบ 5 ดีไซน์: nextlevelbuilder/ui-ux-pro-max-skill, Leonxlnx/taste-skill, pbakaus/impeccable, hugohe3/ppt-master
รอบ 6 เขียนและวิดีโอ: heygen-com/hyperframes, coreyhaines31/marketingskills
รอบ 7 connector: Playwright MCP (ฟรี รันในเครื่อง) ส่วน Perplexity, Firecrawl, PostHog, Composio ข้ามไปก่อนจนกว่าผมจะมีบัญชี
ยังไม่รู้ repo ข้ามไปก่อน: Ponytail, REA, Archify, Diagram Design, OpenMontage, I Have ADHD

เริ่มจากรอบ 1
```

---

## 4. AI free token

```text
ช่วยตั้งค่าโมเดล AI ฟรีไว้ใช้ตอนโควตา Claude หมด หรือใช้กับงานที่ไม่จำเป็นต้องใช้ Claude ผมใช้ Windows 11, RAM 32 GB DDR5

กติกา:
- ห้ามแปะหรือขอ API key ในแชท ให้บอกวิธีให้ผมใส่เองเป็น environment variable ของ Windows และห้ามเขียน key ลงไฟล์ในโปรเจกต์หรือ repo
- ห้ามต่อ Claude Code หรือบัญชี Claude ของผมเข้ากับ proxy หรือ gateway ของคนอื่น
- ก่อนติดตั้งโปรแกรมใด ๆ บอกก่อนว่าจะลงอะไร จากที่ไหน ใช้พื้นที่เท่าไร แล้วรอผมตกลง

ลำดับ:
1. โมเดลในเครื่อง (ฟรี และข้อมูลไม่ออกจากเครื่อง): เช็กการ์ดจอและ VRAM ก่อน แล้วแนะนำว่าควรใช้ Ollama หรือ LM Studio เช็กชื่อรุ่น Qwen ล่าสุดที่มีจริงจากเว็บทางการ (เครื่องมี RTX 3050 VRAM 6 GB รุ่น 18 GB จะช้ามาก ให้เลือกรุ่นเล็ก 7B หรือต่ำกว่าแบบ Q4 และเก็บไฟล์โมเดลไว้ไดรฟ์ D:) เลือกขนาดที่เครื่องรันไหว ติดตั้ง ทดสอบถามตอบ และวัดความเร็ว
2. NVIDIA API ฟรี: พาผมสมัครและสร้าง key เองที่ build.nvidia.com แล้วให้ผมใส่ key เป็น environment variable จากนั้นทดสอบเรียกด้วยคำสั่งสั้น ๆ และเช็กโควตาฟรีล่าสุดจากหน้าเว็บทางการ
3. สรุปว่าเอาโมเดลฟรีพวกนี้ไปใช้กับโปรแกรมอะไรได้บ้าง (เช่น OpenCode หรือ Continue ใน VS Code) และเช็กเอกสารของ claude-mem ว่าตั้งให้ใช้โมเดลฟรี (เช่นผ่าน OpenRouter) เป็นตัวสรุปความจำแทน Claude ได้ไหม เพื่อประหยัดโควตา ขั้นนี้ยังไม่ต้องเปลี่ยนอะไร แค่สรุปให้ดู
4. OmniRoute (github.com/diegosouzapw/OmniRoute): ยังไม่ต้องลง แค่อ่าน README แล้วสรุปความเสี่ยงให้ผมตัดสินใจ (โค้ดจะถูกส่งไปผู้ให้บริการหลายเจ้า และบางเจ้าอาจนำไปเทรนโมเดล)
```

---

## จัดหน้า Desktop: พักไว้

ยังไม่มี prompt เพราะตกลงกันว่าจะทำด้วยกันทีหลัง แผนเดิมยังอยู่ใน [PLAN.md](PLAN.md) Phase 4

ยกเว้นตัวเลือกเดียวที่เตรียมไว้แล้ว: **Dock แบบ Mac ใน Aura Desk** (ค่าเริ่มต้นปิด หน้าจอไม่เปลี่ยนจนกว่าจะเปิดเอง) ดู prompt และดีไซน์ที่ [PROMPT-DOCK-MAC.md](PROMPT-DOCK-MAC.md)

ตัวเลือกอื่นที่เตรียม prompt ไว้แล้ว (ค่าเริ่มต้นปิดทั้งหมด) ลำดับที่ทำบนคอม: แมว → Dock → แจ้งเตือน → หิมะและชุดธีม
- **ศูนย์แจ้งเตือนของ Aura Desk + Facebook, Instagram, LINE, Discord**: [PROMPT-NOTIFY-SOCIAL.md](PROMPT-NOTIFY-SOCIAL.md)
- **ให้ ChatGPT ออกแบบหน้าตาทั้งหมด** (Aura Desk, Dock, แจ้งเตือน, แมว): [PROMPT-DESIGN-GPT.md](PROMPT-DESIGN-GPT.md)
  - ✅ ทำแล้ว (19 ธ.ค.) เลือกแนว A กระจกใส โหมดมืด ภาพ 15 ภาพอยู่ใน [design/gpt/](design/gpt/) สเปกสไตล์ที่ [design/STYLE-GUIDE.md](design/STYLE-GUIDE.md)
- **ให้ Gemini (บัญชีโรงเรียน) ช่วยตรวจ แก้ภาพ ทำโหมดสว่าง หน้าจอที่ยังขาด และต้นแบบกดเล่นได้**: [PROMPT-DESIGN-GEMINI.md](PROMPT-DESIGN-GEMINI.md)
- **หิมะบนเดสก์ท็อป ชุดธีมสลับคลิกเดียว ศูนย์ควบคุม หน้ารวมแอป** (ตัวเลือก ค่าเริ่มต้นปิด ทำหลังงานแจ้งเตือน): [PROMPT-SEASON-THEME.md](PROMPT-SEASON-THEME.md)

---

## 5. แอปแมวเดินเล่น (ทำทีหลัง)

> ⚠️ prompt ข้อนี้ (Tauri) เลิกใช้แล้ว แมวย้ายไปอยู่ใน Aura Desk ใช้ [cat-pet/PROMPT-AURADESK.md](cat-pet/PROMPT-AURADESK.md) แทน

```text
ผมมีต้นแบบแมวเดินเล่นบนหน้าจอ (desktop pet) เป็นไฟล์ HTML ไฟล์เดียว อยู่ใน repo github.com/mongkhonrapatnamo-ai/Claude branch claude/gracious-darwin-2hh83d ที่ cat-pet/index.html และสเปกอยู่ที่ cat-pet/README.md (ถ้า clone ไม่ได้ ให้บอกผม ผมจะดาวน์โหลดไฟล์มาวางให้)

ช่วยทำให้เป็นแอป Windows 11 จริงด้วย Tauri 2 โดยมีสิ่งเหล่านี้:
- หน้าต่างใสเต็มจอ ลอยเหนือทุกหน้าต่าง ไม่มีขอบ และไม่โผล่ใน taskbar
- คลิกทะลุได้ทุกที่ ยกเว้นบนตัวแมว ซึ่งยังลาก ลูบ และแตะได้เหมือนในต้นแบบ
- แมวเดินบนขอบบนของ taskbar จริง และปีนขึ้นขอบบนของหน้าต่างที่เปิดอยู่จริง (อ่านตำแหน่งหน้าต่างด้วย Windows API ฝั่ง Rust)
- ใช้พฤติกรรม ท่าทาง และตัววาดแมวจาก index.html เดิม แต่ตัดฉากจำลองออก (ท้องฟ้า หน้าต่างปลอม taskbar ปลอม)
- ไอคอนที่ system tray มีเมนู: ตั้งค่า (เปิดแผงปรับแต่งเดิมเป็นหน้าต่างแยก), ให้อาหาร, โยนไหมพรม, เลเซอร์, ซ่อน, เปิดพร้อม Windows, ออก
- บันทึกการตั้งค่าแมวไว้ในเครื่อง
- กินเครื่องน้อย: ลดเฟรมเรตตอนแมวนอน และหยุดวาดตอนซ่อน

ขั้นตอน: วางแผนให้ผมดูก่อน → สร้างโปรเจกต์ใน cat-pet/app → เช็กว่าเครื่องมี Rust และ WebView2 ไหม ถ้าผมไม่อยากลง Rust ให้ทำ GitHub Actions (windows-latest) build ไฟล์ .exe ให้แทน → ทดสอบบนเครื่องผม
```
