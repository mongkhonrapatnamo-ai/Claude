# Prompt: ต่อแมวเดินเล่น (CatPet) เข้ากับ Aura Desk

คัดลอกทั้งหมดในกรอบข้างล่างไปวางในแชท Claude บนคอม (แชทที่เข้าถึง `D:\widget` ได้)

---

```text
งานนี้: เอาแมวเดินเล่น "CatPet" มาใส่ใน Aura Desk (D:\widget, .NET 10 WPF, v2.4.0) ให้แมวเดินอยู่บนเดสก์ท็อปจริง
ตอบเป็นภาษาไทย ทำตามลำดับ และรายงานผลแต่ละขั้น

กฎความปลอดภัย (ห้ามข้าม)
1. ก่อนแก้อะไรใน D:\widget ให้สำรองทั้งโฟลเดอร์ไปที่ D:\widget-backup-<วันเวลา> แล้วบอกผมว่าสำรองไว้ที่ไหน
2. ห้ามลบไฟล์ใด ๆ ห้ามแตะไฟล์บน Desktop ห้ามใส่ API key ลงไฟล์ ห้ามขอ key ในแชท
3. ห้ามออก release / ห้ามส่ง self-update / ห้ามแก้ระบบลายเซ็นอัปเดตของ Aura Desk ให้ build แล้วทดสอบในเครื่องเท่านั้น
4. ถ้า D:\widget เป็น git repo ให้ commit ในเครื่องได้ แต่ห้าม push จนกว่าผมสั่ง
5. ก่อนแก้ HKCU Run key หรือปิด/เปิด Aura Desk ตัวที่รันอยู่ ให้บอกผมก่อน

ขั้น 1: เอาโค้ดมา
- โค้ดอยู่ใน GitHub repo mongkhonrapatnamo-ai/Claude สาขา claude/gracious-darwin-2hh83d โฟลเดอร์ cat-pet/engine
  ลอง: git clone --depth 1 --branch claude/gracious-darwin-2hh83d https://github.com/mongkhonrapatnamo-ai/Claude D:\catpet-src
  ถ้า clone ไม่ได้ (repo ส่วนตัว / ยังไม่ล็อกอิน) ให้ใช้ไฟล์ catpet-engine.zip ที่ผมดาวน์โหลดไว้ (ถามผมว่าอยู่ไหน) แตกไปที่ D:\catpet-src\cat-pet\engine
- คัดลอก cat-pet\engine ทั้งโฟลเดอร์ไปไว้ที่ D:\widget\external\CatPet (ไม่เอา bin/obj)
- อ่าน D:\widget\external\CatPet\README.md ก่อน: เป็นคู่มือโฮสต์ภาษาไทย (หน่วย, ลูปเฟรม, หน้าต่าง layered, surfaces, เสียง, ประหยัดพลังงาน)
- รัน dotnet test ใน D:\widget\external\CatPet ต้องได้ Passed 70/70 ถ้าไม่ผ่านให้หยุดแล้วส่งผลมา

สิ่งที่มีแล้ว
- CatPet.Engine (net10.0, C# ล้วน): สมองแมว 22 สถานะ ฟิสิกส์ กระโดดขึ้นลง เกาะหน้าต่างที่ขยับ ลาก-โยน แตะ=ร้อง ชี้ค้าง=คราง
  ให้อาหาร ไหมพรม เลเซอร์ เรียกแมว กลางคืนง่วงไว วาดได้ทั้ง pixel และ anime, เสียงร้อง/คราง (สร้าง WAV เอง), PNG,
  WindowEdges (หาขอบบนหน้าต่างที่มองเห็นจริง), CatPreview (พรีวิว/ไอคอน)
- CatPet.Host (net10.0-windows, WPF) เขียนไว้บางส่วน:
  Native.cs (P/Invoke + DpiScope), LayeredWindow.cs (หน้าต่างแมว per-pixel alpha, ไม่แย่งโฟกัส, เมาส์/ทัช),
  WindowScanner.cs (จอ + หน้าต่าง → ScreenArea/Surface หน่วยโลก, ตรวจแอปเต็มจอ)

ขั้น 2: เขียน CatPet.Host ให้ครบ (ใน D:\widget\external\CatPet\src\CatPet.Host)
หน่วยโลก = DIP ของจอหลัก = พิกเซลจริง ÷ สเกลจอหลัก (WindowScanner.Scale) และ render ด้วย cat.Render(WindowScanner.Scale)
frame.DeviceLeft/DeviceTop คือพิกัดพิกเซลจริงบนจอ, frame.Pixels เป็น premultiplied BGRA ส่งเข้า LayeredWindow.Update ได้ตรง ๆ
เพิ่มไฟล์:
a) CatPetSettings.cs: JSON { cats:[CatProfile...], sel, sound, volume, scale, followCursor, pauseOnFullscreen, climbWindows, enabled }
   เก็บที่ %AppData%\CatPet\settings.json (ให้ส่ง path อื่นได้) แมวเริ่มต้น 2 ตัว: new CatProfile() (Cha Yen / ชาเย็น) และ CatProfile.DefaultMali() (Kati / กะทิ)
   ใช้ CatProfile.ToJson/FromJson (ทนค่าพัง) แมวสูงสุด CatWorld.MaxCats = 4
b) SoundBox.cs: เล่น SoundSynth.Meow(pitch) / SoundSynth.PurrLoop() ด้วย WPF MediaPlayer
   แคชไฟล์ WAV ที่ %TEMP%\CatPet (ปัด pitch ทีละ 0.05) เสียงครางวนด้วย MediaEnded, ปิดเสียงได้, ปรับระดับเสียงได้
c) LabelWindow: ป้ายชื่อ (cat.ShowName) และกล่องคำพูด (cat.Bubble.Text, .Alpha) วาดด้วย FormattedText → RenderTargetBitmap
   → พิกเซล แล้วใส่ LayeredWindow แบบ click-through แคชตามข้อความ วางเหนือ cat.Box
d) CatPetHost.cs (คลาสหลัก, public):
   - new CatPetHost(settingsPath?) ; Start() Stop() Show() Hide() ToggleVisible() Feed() ToggleYarn() ToggleLaser() Call() OpenSettings()
   - RegisterSurface(Window w, SurfaceKind kind, Thickness? inset) และ RegisterSurface(IntPtr hwnd, SurfaceKind kind)
     สำหรับวิดเจ็ต/Dock/Island ของ Aura Desk (ส่งเป็น HostSurface เข้า ScanSurfaces เพื่อให้มีลำดับบัง-ซ้อนถูกต้อง)
   - IsCatWindow(IntPtr hwnd) และ CatWindowHandles ให้ฟีเจอร์อื่นของ Aura Desk ข้ามหน้าต่างแมว (คลาสหน้าต่าง "CatPet.Layered")
   - event MenuOpening ให้ Aura Desk เติมเมนูได้, event SettingsChanged
   - ลูป: CompositionTarget.Rendering จำกัดเฟรมตาม world.SuggestedFps (60 หรือ 20 ตอนแมวพัก), ระหว่างซ่อน/เต็มจอใช้ DispatcherTimer 1 Hz
     ต่อเฟรม: GetCursorPos → world.SetCursor(x/scale, y/scale) ; ทุก ~0.1 วิ world.SetSurfaces(scanner.ScanSurfaces(...)) ;
     ทุก 2 วิ หรือเมื่อ SystemEvents.DisplaySettingsChanged → world.SetScreens(scanner.ScanScreens()) ;
     world.Step(dt) ; world.DrainEvents() → เสียง ; ทุกแมว: f = cat.Render(scale), วาด particle ที่ p.Owner == cat ด้วย f.Draw(Sprites.Particle(p, scale), p.X, p.Y),
     แล้ว window.Update(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop) ; ชาม/ไหมพรม/เลเซอร์ ใช้ Sprites.Bowl/Yarn/LaserDot
     ในหน้าต่าง click-through ของมันเอง (sprite.DevicePosition) ; ทุก ~2 วิ BringToTop() กันโดน taskbar ทับ
   - เมาส์บนหน้าต่างแมว: LBUTTONDOWN → Capture + world.Pointer(Down, x/scale, y/scale, touch) ; MOUSEMOVE → Pointer(Move) ;
     LBUTTONUP → Pointer(Up) + Release ; CAPTURECHANGED ระหว่างลาก → Pointer(Cancel) ; RBUTTONUP → เปิด ContextMenu (Placement=MousePoint)
     เมนูภาษาไทย: ให้อาหาร, ไหมพรม, เลเซอร์, เรียกแมว, ตั้งค่าแมว..., ซ่อนแมว
   - world.ReducedMotion = !SystemParameters.ClientAreaAnimation ; ซ่อนแมวเมื่อ scanner.FullscreenInFront() (ถ้าเปิด pauseOnFullscreen)
   - เพิ่ม/ลบแมวตาม settings: world.AddCat(profile, dropIn: true) / world.RemoveCat ; เปลี่ยนหน้าตา: cat.Profile = ... ; ขนาด: world.Scale
e) SettingsWindow.cs: หน้าต่างตั้งค่าภาษาไทย เลียนแบบแผงของต้นแบบ cat-pet/index.html:
   รายชื่อแมว (เพิ่ม/ลบ/สุ่ม/preset จาก CatProfile.Presets), ชื่อ, สไตล์ pixel/anime, สี (ช่องสี + hex), ลาย (CatProfile.Patterns),
   ปริมาณขาว, ตา 2 สี, ขนาด/อ้วน/ขา/หาง/หู, ปลอกคอ/กระดิ่ง/ผ้าพันคอ/หมวก (CatProfile.Hats), นิสัย (Play/Lazy/Cuddle/Talk/Curious),
   ตัวเลือกรวม (เสียง, ขนาดทั้งหมด, เดินตามเมาส์, ปีนหน้าต่าง, หยุดตอนเต็มจอ) พรีวิวสดด้วย CatPreview.Render(profile, pose, time, scale)
   ข้อความ label มีใน CatProfile.Labels (ภาษาตาม Lang.Code อังกฤษเป็นค่าเริ่มต้น ดู README หัวข้อภาษา)
ข้อควรระวัง: ถ้าโปรเจกต์ใช้ทั้ง UseWPF และ UseWindowsForms ชื่อ Application จะชนกัน ให้เขียน System.Windows.Application เต็ม ๆ
สร้าง/ใช้ LayeredWindow บน UI thread เท่านั้น

ขั้น 3: ต่อเข้า Aura Desk
- เพิ่ม ProjectReference ไปที่ external\CatPet\src\CatPet.Host\CatPet.Host.csproj (และเพิ่มเข้า .sln ของ Aura Desk)
- ตอน App เริ่ม (หลังหน้าต่างหลักพร้อม) สร้าง CatPetHost หนึ่งตัว เรียก Start() ถ้าตั้งค่า enabled ; ปิดแอปเรียก Dispose()
- ใส่เมนูแมวใน Orbit ring, Island bar และเมนูถาด: แสดง/ซ่อนแมว, ให้อาหาร, ไหมพรม, เลเซอร์, เรียกแมว, ตั้งค่าแมว
- เพิ่มสวิตช์ "แมวเดินเล่น" ในหน้าตั้งค่าของ Aura Desk
- RegisterSurface ให้หน้าต่างวิดเจ็ตทุกตัว (SurfaceKind.Widget), Dock (Dock), Island (Island) ถ้าหน้าต่างมีขอบโปร่งใสให้ส่ง inset ให้ตรงกับส่วนที่มองเห็น
- ตรวจทุกที่ใน Aura Desk ที่ไล่หน้าต่าง (EnumWindows / รายการแอปใน Dock / carousel / saved desktops / see-through taskbar)
  ให้ข้ามหน้าต่างแมวด้วย host.IsCatWindow(hwnd) หรือชื่อคลาส "CatPet.Layered"
- ถ้า Aura Desk มี live wallpaper เป็นหน้าต่างเต็มจอ ต้องไม่ถูกนับว่า "เต็มจอ" (ไม่งั้นแมวจะหายตลอด) ทดสอบด้วย

ขั้น 4: ทดสอบบนเครื่องจริง แล้วรายงานเป็นตาราง ผ่าน/ไม่ผ่าน
- แมวตกลงมายืนบน taskbar, เดิน นั่ง นอน เลียขน, ไม่แย่งโฟกัสตอนพิมพ์งาน, คลิกส่วนโปร่งใสรอบแมวทะลุไปหน้าต่างข้างหลังได้
- กระโดดขึ้นขอบบนหน้าต่าง, ลากหน้าต่างแล้วแมวขยับตาม, ย่อหน้าต่างแล้วแมวตก, หน้าต่างอื่นบังแล้วแมวไม่ยืนกลางอากาศ
- ลากแมวแล้วโยน, แตะ = ร้อง, ชี้ค้าง = คราง (มีเสียง), ให้อาหาร/ไหมพรม/เลเซอร์/เรียกแมว ทำงาน
- ยืนบนวิดเจ็ต / Dock / Island ได้
- เปิดวิดีโอเต็มจอหรือเกม แมวซ่อน แล้วกลับมาเมื่อออก
- สเกลจอ 100/125/150% และหลายจอ (ถ้ามี) ตำแหน่งตรง
- CPU ตอนแมวพัก ควรต่ำกว่า ~2% และ RAM ไม่โตขึ้นเรื่อย ๆ ใน 10 นาที
- ส่งภาพหน้าจอ 2-3 ภาพ และบอกไฟล์ที่แก้ทั้งหมด
ถ้าติดตรงไหนที่ต้องตัดสินใจเรื่องหน้าตา/พฤติกรรม ให้ถามผมก่อน อย่าเดาเอง
```
