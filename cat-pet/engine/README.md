# CatPet.Engine — ตัวแมวสำหรับ Aura Desk

ไลบรารี C# (.NET 10) ที่ย้ายมาจากต้นแบบ `cat-pet/index.html` ทั้งชุด ได้แก่ นิสัยแมว 26 สถานะ โครงกระดูก (ขาแบบ IK 2 ท่อน หางแบบโซ่)
ตัววาดภาพในหน่วยความจำ (แบบพิกเซลและแบบอนิเมะ) ฟิสิกส์ (กระโดด ตก ขว้าง) ของเล่น (ชามข้าว ไหมพรม เลเซอร์) เอฟเฟกต์ (Z หัวใจ โน้ต ฝุ่น)
และเสียง (ร้องเหมียว ครางครืด ๆ)

ไลบรารีนี้**ไม่ขึ้นกับ WPF หรือ Win32 เลย** ฝั่ง Aura Desk (โฮสต์) มีหน้าที่บอกตำแหน่งจอ ขอบหน้าต่าง และเมาส์ แล้วนำภาพที่ได้ไปแสดง

```
engine/
├─ CatPet.Engine.slnx
├─ src/CatPet.Engine/        ← ไลบรารี (ให้ Aura Desk อ้างถึงโปรเจกต์นี้)
├─ tests/CatPet.Engine.Tests ← xUnit 331 ข้อ
├─ tools/CatPet.Snapshots    ← วาดภาพรวมทุกท่าออกมาเป็น PNG และสร้างไฟล์เสียง WAV
└─ docs/                     ← ภาพรวมที่วาดไว้แล้ว: poses, breeds, hats-patterns, world
```

```powershell
dotnet test                                                  # ทดสอบทั้งหมด
dotnet run --project tools/CatPet.Snapshots -- snapshots     # ภาพ poses / breeds / hats-patterns / world + เสียง
dotnet run --project tools/CatPet.Snapshots -- --play play  # เฟรมภาพตัวอย่างของเล่นและของตกแต่ง (ใส่ไฟล์ .auracat ต่อท้ายได้)
dotnet run --project tools/CatPet.Snapshots -- --recolor <pack.auracat> <map.json>   # ใส่ตารางเปลี่ยนสีให้แพ็ก
dotnet run --project tools/CatPet.Snapshots -- --colors colors <pack.auracat>        # เฟรมแมวจากแพ็กในสีขน 8 สีและพันธุ์ไทย 8 แบบ (ต่อท้าย all ได้ทุกท่า)
dotnet run --project tools/CatPet.Snapshots -- --reel reel <pack.auracat>            # ฉากห้องแมวสำหรับคลิปแนวตั้ง (ต่อด้วย tools/reel/make_reel.py)
dotnet run --project tools/CatPet.Snapshots -- --eat reel <pack.auracat>             # ฉากแมวสองตัวกินข้าวจากชาม สำหรับคลิปเดียวกัน
python3 -I tools/reel/make_reel.py colors reel reel.mp4 cover.png [brand]             # คลิปแนวตั้งพร้อมเพลงและเสียงประกอบ (tools/reel/reel_audio.py)
python3 -I tools/brand/make_logo.py fonts ../../design/brand                          # โลโก้ Mewander ทุกขนาดและ .ico ทั้งคำอังกฤษและ -th (ฟอนต์ดูใน design/brand/README.md)
python3 -I tools/reel/make_promo.py colors reel ../../design/brand fonts promo.mp4 cover.jpg   # คลิปโปรโมท Mewander
python3 -I tools/packfix/set_name.py <pack.auracat> "<name>" --th "<ชื่อไทย>"          # เปลี่ยนชื่อที่แสดงของแพ็ก (id เดิม)
dotnet run --project tools/CatPet.Snapshots -- --outfits out <pack.auracat>           # ทุกชุดในทุกเฟรม
dotnet run --project tools/CatPet.Snapshots -- --xmas-art out <pack.auracat>          # ธีมคริสต์มาส: หิมะ ต้นไม้ ของขวัญ (XmasArt.cs คือตัวอย่างลำดับการวาด)
dotnet run --project tools/CatPet.Snapshots -- --mischief out <3d.auracat> <pixel.auracat>   # โหมดซน (ต่อด้วย tools/reel/make_mischief.py)
dotnet run --project tools/CatPet.Snapshots -- --thumbs out <pack.auracat>...         # ภาพเล็กของแต่ละโมเดล
dotnet run -c Release --project tools/CatPet.Snapshots -- --bench
```

ข้อความและชื่อในภาพกับคลิปเป็นภาษาอังกฤษ ถ้าจะทำฉบับไทยให้ตั้ง `CATPET_LANG=th` ทั้งตอนรันตัว Snapshots และสคริปต์ Python
(ชื่อสีในคลิปมาจากโฟลเดอร์ colors จึงต้องทำ colors ด้วยภาษาเดียวกับคลิป)

แมว 3D ทำด้วย Blender: [tools/cat3d/README.md](tools/cat3d/README.md) แอปมือถือที่ใช้เครื่องยนต์นี้: [../android/README.md](../android/README.md)

ความเร็ว (วัดบนเครื่อง cloud 4 คอร์ ที่สเกล 125%): แมวพิกเซล 4 ตัวใช้ ~1.2 ms/เฟรม แมวอนิเมะ 4 ตัวใช้ ~4.8 ms/เฟรม รวมทั้งคิดและวาด
แมววาดใหม่เฉพาะตอนที่ภาพเปลี่ยน แมว 3D จึงใช้เฉลี่ยไม่ถึง 0.1 ms/เฟรมต่อตัว (สเกล 150%)

---

## หน่วยและพิกัด

- **world** ใช้หน่วยเดียวทั้งโลก แกน y ชี้ลง คำแนะนำ: ใช้ *พิกเซลจริง ÷ สเกลจอหลัก* (DIP ของจอหลัก) ทุกจอ
  แล้วเรียก `cat.Render(primaryScale)` ทุกตัว ภาพที่ได้จะเป็นพิกเซลจริง แมวจึงมีขนาดจริงเท่ากันทุกจอ
- `(cat.X, cat.Y)` คือจุดระหว่างอุ้งเท้า บนพื้นที่แมวยืน
- พิกเซลทุกภาพเป็น **premultiplied 0xAARRGGBB** วางเรียงแถวจากบนลงล่าง ตรงกับ WPF `PixelFormats.Pbgra32`
  และ DIB 32 บิตแบบ top-down ที่ `UpdateLayeredWindow` ใช้

## ลูปหลักของโฮสต์ (โครงตัวอย่าง)

```csharp
var world = new CatWorld();                          // หรือ new CatWorld(seed) เมื่อต้องการให้ผลซ้ำได้
world.SetScreens(screens);                           // ScreenArea(Index, Bounds, WorkArea) ทุกจอ
foreach (var p in LoadProfiles()) world.AddCat(p);   // CatProfile.FromJson(...)

// ทุกเฟรม (CompositionTarget.Rendering หรือ timer ตาม world.SuggestedFps)
world.SetCursor(cursorX, cursorY);                   // GetCursorPos แปลงเป็น world
if (surfacesDirty || everyFewFrames) world.SetSurfaces(CollectSurfaces());
world.Step(dt);                                      // วินาทีจริง ไลบรารีจะซอยเป็นช่วงละไม่เกิน 50 ms เอง
foreach (var cat in world.Cats)
{
    var f = cat.Render(primaryScale);                // CatFrame: Pixels, Width, Height, DeviceLeft, DeviceTop
    foreach (var p in world.Particles)
        if (p.Owner == cat) f.Draw(Sprites.Particle(p, primaryScale), p.X, p.Y);
    catWindows[cat.Id].Update(f);                    // UpdateLayeredWindow ไปที่ (DeviceLeft, DeviceTop)
                                                     // f.Version เท่าเดิม = ภาพเดิม แค่ย้ายหน้าต่างพอ
}
foreach (var e in world.DrainEvents()) HandleSound(e);
```

## หน้าต่างของแมว (แนะนำ)

- ใช้หน้าต่าง Win32 แบบ layered **หนึ่งบานต่อแมวหนึ่งตัว** สไตล์ `WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE`
  แล้วส่งภาพด้วย `UpdateLayeredWindow(..., ULW_ALPHA)`
  - ขนาดภาพ**คงที่** เปลี่ยนเฉพาะเมื่อเปลี่ยนขนาดแมว สไตล์ หรือสเกลจอ จึงแค่ย้ายหน้าต่างไปตาม `DeviceLeft/DeviceTop` ทุกเฟรม
  - พิกเซลที่ alpha = 0 จะปล่อยให้คลิกทะลุไปถึงหน้าต่างข้างหลังเอง (ต้องไม่ใส่ `WS_EX_TRANSPARENT`
    ไม่เช่นนั้นจะลูบหรือหยิบแมวไม่ได้)
- เมาส์บนตัวแมว:
  - ส่ง `world.Pointer(PointerAction.Down/Move/Up, x, y, isTouch)` เป็นพิกัด world
  - ตอนกดค้างให้ `SetCapture` ไว้ เพื่อให้ Move/Up ยังมาถึงขณะลากออกนอกหน้าต่าง
  - ผลที่ได้: แตะสั้นแมวจะร้อง, กดค้าง 0.45 วินาที หรือขยับเมาส์ไปมาบนตัวแมว (รวมอย่างน้อย 26 หน่วย) เป็นการลูบ, ลากเกิน 8 หน่วยคือหยิบแมวขึ้นมา
    และปล่อยระหว่างลากคือขว้าง
  - เมาส์ที่วางนิ่งไม่นับเป็นการลูบ แมวเดินผ่านไปได้ และแมวเลิกท่าลูบเองภายใน 2 วินาทีหลังมือหยุด
  - `SetCursor` ต้องเป็นตำแหน่งจริงบนจอ (`GetCursorPos`) **ห้ามใช้ตำแหน่งที่เทียบกับหน้าต่างแมว** เพราะหน้าต่างขยับตามแมว จะเหมือนมือกำลังลูบ
- ป้ายชื่อและกล่องคำพูดให้ WPF เป็นคนวาดข้อความเอง (ไลบรารีไม่วาดตัวอักษร):
  - `cat.Bubble` (มี `Text` และ `Alpha`)
  - `cat.ShowName` + `cat.Profile.Name`
  - ใช้ `cat.Box` (กรอบของตัวแมวใน world) เป็นตำแหน่งอ้างอิง

- เขียนลง `f.Pixels` เองได้ แต่ต้องเรียก `f.Touch()` หลังเขียน ไม่อย่างนั้นรอยเขียนจะค้างอยู่ในเฟรมต่อไป (`f.Draw` เรียกให้แล้ว)
- จอแคบอย่างมือถือ: `world.KeepInView = true` แมวจะไม่ยืนล้ำออกนอกขอบจอ และใช้ `f.AnchorX/AnchorY` (จุดระหว่างอุ้งเท้าในภาพ) กับ `f.WorldX/WorldY`
  เมื่อต้องการวาดภาพขนาดเดิมแล้วให้การ์ดจอขยาย (ดู `Scene.cs` ใน [../android](../android/README.md))

## พื้นผิวที่แมวเดินได้ (`SetSurfaces`)

| Kind | ที่มา |
|---|---|
| `Ground` | ไม่ต้องส่ง ไลบรารีใช้ขอบล่างของ `WorkArea` แต่ละจอเป็นพื้นให้เอง จอที่พื้นสูงเท่ากันและวางชิดกันจะต่อเป็นพื้นเดียว จอที่พื้นสูงต่างกัน แมวกระโดดข้ามไปมาเองได้ |
| `Window` | ขอบบนของหน้าต่างแอปที่มองเห็น ใช้ `DWMWA_EXTENDED_FRAME_BOUNDS` และข้ามหน้าต่างที่ย่อ ขยายเต็มจอ ถูก cloak เป็น tool window หรือเป็นหน้าต่างแมวเอง ถ้าขอบบนถูกหน้าต่างอื่นทับ ให้ตัดส่วนที่ถูกทับออก (หรือส่งเฉพาะช่วงที่ยาวที่สุดที่มองเห็น) |
| `Widget` / `Dock` / `Island` | ขอบบนของวิดเจ็ต Dock และ Island bar ของ Aura Desk |

- `Id` ต้องคงเดิมตลอดอายุพื้นผิวนั้น (สำหรับหน้าต่างใช้ HWND):
  - ถ้าหน้าต่าง**ย้ายที่**โดยกว้างเท่าเดิม แมวที่ยืนอยู่บนนั้นจะเลื่อนตามไปด้วย
  - ถ้า**ปิด**หรือหายไป แมวจะร่วงลงมา
  - ถ้า**หดจนแมวหลุดขอบ** แมวก็ร่วงเหมือนกัน
- พื้นผิวที่กว้างน้อยกว่า 40 หน่วยจะถูกข้าม
- ถ้าส่งพื้นผิว `Ground` มาเอง ไลบรารีจะใช้ชุดนั้นแทนพื้นที่คำนวณจาก WorkArea

## คำสั่ง (ผูกกับ Orbit, Island และถาด)

| ปุ่ม | เรียก |
|---|---|
| ให้อาหาร | `world.Feed()` หรือ `world.Feed(x)` เพื่อวางชามตรงตำแหน่ง x |
| ชามอาหารอัตโนมัติ | `world.AutoFeed = true` ชามวางบนพื้นตลอด เติมเองครั้งแรกใน 12–30 วินาที แล้วทุก 4–8 นาที แมวที่ว่างจะเดินมากิน (ค่าเริ่มต้นของเครื่องยนต์คือปิด โฮสต์เปิดจากการตั้งค่า) |
| ใช้ชีวิตตามเวลา | `world.DayRhythm = true` ดูหัวข้อ "ชีวิตตามเวลา" (ค่าเริ่มต้นของเครื่องยนต์คือปิด โฮสต์เปิดจากการตั้งค่า) |
| ไหมพรม เปิด/ปิด | `world.ToggleYarn()` |
| ลูกบอล / หนูของเล่น | `world.AddToy(ToyKind.Ball)` / `world.AddToy(ToyKind.Mouse)` (หรือ `Command(CatCommand.AddBall / AddMouse)`) |
| เก็บของเล่นทั้งหมด | `world.ClearToys()` |
| ไม้ตกแมว เปิด/ปิด | `world.ToggleWand()` ขนนกห้อยจากเคอร์เซอร์ (เปิดแล้วเลเซอร์ปิดเอง) |
| เลเซอร์ เปิด/ปิด | `world.ToggleLaser()` จุดเลเซอร์จะวิ่งตามเคอร์เซอร์ วาดด้วย `Sprites.LaserDot()` ที่ `world.Laser.X/Y` (เปิดแล้วไม้ตกแมวปิดเอง) |
| ลูกบอลที่อยู่บนจอตลอด | `world.KeepBall = true` ลายจาก `world.BallLook` (0–5 ชื่อใน `Sprites.BallNames`) ไม่นับรวมใน `MaxToys` หายแล้วตกลงมาใหม่ `ClearToys()` ไม่เก็บลูกนี้ |
| ธีมคริสต์มาส | `world.Season = Season.Christmas` ดูหัวข้อ "ธีมคริสต์มาสและหิมะ" |
| โหมดซน | `world.Mischief.On = true` ดูหัวข้อ "โหมดซน" |
| เรียกแมว | `world.Call()` |
| ซ่อนแมว | โฮสต์ซ่อนหน้าต่างและหยุดเรียก `Step` เอง |

ชาม (`Sprites.Bowl(world.Bowl.Food)`) และของเล่น (`Sprites.Toy(toy)`) เป็นภาพเล็ก ให้แสดงในหน้าต่าง layered เล็ก ๆ ของมันเอง (ชามอยู่หน้าแมว หน้าแมวที่ก้มกินจะจุ่มลงในชาม)

## ของเล่นและของตกแต่ง

ภาพตัวอย่าง: [design/cat/play-preview.gif](../../design/cat/play-preview.gif)

**ของเล่น** (`world.Toys` สูงสุด `CatWorld.MaxToys` = 6 ชิ้น)

| ชนิด | นิสัย |
|---|---|
| `Yarn` ไหมพรม | กลิ้งนิดหน่อย เด้งต่ำ |
| `Ball` ลูกบอล | เด้งสูง กลิ้งไกล แมววิ่งไล่ |
| `Mouse` หนูของเล่น | ไถลไปแล้วหยุด บางทีวิ่งหนีเองเหมือนหนูไขลาน โดยเฉพาะหลังโดนตะปบ |

- แมวขี้เล่นจะมาเล่นเองเมื่อมีของเล่นใหม่หรือของเล่นถูกขว้าง
- **หยิบและขว้างด้วยเมาส์**: `world.Pointer(...)` จัดการให้เอง กดบนของเล่นแล้วลาก ปล่อยแล้วของเล่นพุ่งไปตามความเร็วเมาส์
  แตะเฉย ๆ ของเล่นจะเด้งขึ้นเล็กน้อย ถ้าโฮสต์ต้องรู้ว่าเคอร์เซอร์อยู่บนของเล่นไหม ใช้ `world.HitTestToy(x, y)`
- ระหว่างผู้ใช้ถือของเล่น (`toy.IsHeld`) แมวที่กำลังเล่นจะนั่งเงยหน้ามองรอ

**ไม้ตกแมว** (`world.Wand`)
- ขนนกห้อยจากเคอร์เซอร์ด้วยเชือกยาว `Length` แกว่งตามการขยับเมาส์ และเด้งไปเมื่อแมวตะปบโดน
- แมวจะค่อย ๆ มาเล่นทีละตัว ไล่ตาม ตะปบตอนขนนกต่ำ หมอบแล้วกระโดดคว้าตอนขนนกอยู่สูง เงยหน้ามองถ้าสูงเกินเอื้อม
  และกระโดดขึ้นหน้าต่างหรือคอนโดถ้าขนนกห้อยอยู่เหนือที่นั้น แมวเหนื่อยแล้วจะเลิกเล่นเอง
- วาดด้วย `Sprites.Wand(world.Wand)` ตำแหน่งยึดคือเคอร์เซอร์ (`AnchorX`, `AnchorY`) วาดเมื่อ `On` และ `Visible`

**ของตกแต่ง** (`world.Furniture` สูงสุด `CatWorld.MaxDecor` = 12 ชิ้น)

| ชนิด | แมวทำอะไร |
|---|---|
| `CatTree` คอนโดแมว | ปีนทีละชั้น 3 ชั้น ชอบไปหมอบหรือนอนบนเบาะชั้นบนสุด |
| `Bed` เบาะนอน | ไปนอนหรือนวดแป้งบนเบาะ |
| `Box` กล่องกระดาษ | กระโดดลงไปนั่งในกล่อง เห็นแค่หัว (ทีละตัว) จะออกเมื่อจะทำอย่างอื่น |
| `Scratcher` ที่ลับเล็บ | ไปยืนลับเล็บ |
| `CatGrass` หญ้าแมว | แทะ ตบใบหญ้า เอาหน้าถู แล้วบางทีวิ่งพล่านต่อ ใบหญ้าไหวตอนโดนตบ (`Decor.Shake`) ช่วงที่ `Shake > 0` ให้วาดใหม่ทุกเฟรม |

| `XmasTree` ต้นคริสต์มาส | ปีนขึ้นไปนั่งโผล่หน้าจากกิ่ง ตะปบลูกแก้วจนหลุดมาเป็นลูกบอล (`CatState.Tree`) |
| `Gift` กล่องของขวัญ | นั่งในกล่อง หรือแอบแล้วปิดฝาก่อนโผล่ออกมา (`CatState.Hide`, `Decor.Open`) |
| `Snowman` ตุ๊กตาหิมะ | มานั่งข้าง ๆ |

- แมวเลือกไปเองตามนิสัย และตอนง่วงมักไปนอนที่เบาะ กล่อง หรือบนคอนโด
- `AddDecor(kind, x)` วางบนพื้นใต้ตำแหน่ง x (ไม่ใส่ x = หาที่ว่างให้), `MoveDecor(d, x)` ย้าย (แมวที่อยู่บนนั้นย้ายตาม),
  `RemoveDecor(d)` เอาออก (แมวที่อยู่บนนั้นร่วงลงมาเอง), `ClearDecor()`
- บันทึกตำแหน่ง: `CatWorld.DecorToJson(world.SaveDecor())` และโหลดกลับด้วย `world.LoadDecor(CatWorld.DecorFromJson(json))`
  ค่าที่เสียหรือชนิดที่ไม่รู้จักจะถูกข้ามทีละชิ้น ไม่ทำให้โปรแกรมล่ม
- ขนาดตาม `world.Scale` (1 พิกเซลของของตกแต่ง = `d.Pixel` หน่วย world เท่ากับพิกเซลของแมวพิกเซล)

**ลำดับการวาด** (หลังสุดไปหน้าสุด)
0. กองหิมะบนหน้าต่างและวิดเจ็ต (`!bank.IsGround`) ส่วนกองหิมะบนพื้น (`bank.IsGround`) วาดหลังข้อ 2 ก่อนแมว
1. ของตกแต่ง: `Sprites.DecorBack(d, deviceScale, world.Time)` ที่ (`d.X`, `d.Y`) หน้าต่างละชิ้น อยู่หลังหน้าต่างแมวทุกบาน
   (ส่ง `world.Time` เพื่อให้พู่ห้อยกับหญ้าไหว วาดใหม่ทุก 0.1–0.2 วินาทีก็พอ)
2. ของเล่น: `Sprites.Toy(toy, deviceScale)` ที่ (`toy.X`, `toy.Y`)
3. แมว: `cat.Render()` ถ้า `cat.InBox` มีค่า ให้วาดหน้ากล่องทับลงในภาพแมวก่อนแสดง
   `frame.Draw(Sprites.DecorFront(cat.InBox, deviceScale, world.Time)!, cat.InBox.X, cat.InBox.Y)` แมวจะดูเหมือนนั่งอยู่ในกล่องหรือในต้นไม้
4. ไม้ตกแมว: `Sprites.Wand(world.Wand, deviceScale)` อยู่หน้าสุด แต่ต้องคลิกทะลุได้
5. เกล็ดหิมะ `world.Snow.DrawFlakes(...)` อยู่หน้าสุดของทั้งหมด คลิกทะลุได้
6. ภาพไอคอนสำหรับเมนู: `Sprites.DecorIcon(kind, pixel)`

ตัวอย่างที่วาดครบทุกชั้น: `Desk.Draw` ใน `tools/CatPet.Snapshots/XmasArt.cs`

## ธีมคริสต์มาสและหิมะ (`Season.cs`, `Snow.cs`, `Festive.cs`)

- `world.Season = Season.Christmas` สวิตช์เดียวได้หิมะ ต้นไม้ ของขวัญ และหมวกให้แมวทุกตัว ปิด (`Season.None`) แล้วหิมะละลาย ชุดและของเดิมกลับมาครบ
  - `world.SeasonOutfits = false` ไม่แต่งตัวให้ แมวที่ผู้ใช้ใส่หมวกหน้าหนาวไว้เองไม่ถูกเปลี่ยน
  - `CatWorld.SeasonAt(DateTime.Now)` บอกว่าช่วงนี้ควรชวนเปิดธีมไหม (10 ธ.ค.–6 ม.ค.)
  - ถ้าโหลดของตกแต่งด้วย `LoadDecor` ให้ตั้ง `Season` หลังจากนั้น
- เปิดหิมะอย่างเดียวได้: `world.Snow.On`, `Amount` (50–400 ค่าปกติ `SnowField.Usual` = 230 แน่นเท่าในคลิปคริสต์มาส ปรับตามขนาดจอเอง จอ 1080p ประมาณ 790 เกล็ด), `Depth` (0.3–1.6), `Style` (พิกเซล/นุ่ม), `OnWindows`
- โปรแกรมเปิดมาโดยธีมเปิดอยู่แล้ว ให้เรียก `world.Snow.Lay()` หนึ่งครั้ง หิมะจะกองอยู่แล้วตั้งแต่แรก ไม่ต้องรอ
- หิมะกองบนพื้นและขอบหน้าต่าง แมวเดินลุยแล้วเป็นร่อง ร่องค่อย ๆ เต็มกลับ แมวเดินช้าลงในหิมะหนา ตะปบเกล็ด ขุด และกระโจนลงกองหิมะเอง
- `Sprites.Snow(bank, deviceScale)` วาดหนึ่งกอง วาดใหม่เฉพาะเมื่อ `bank.Version` เปลี่ยน

## หิมะที่เล่นได้ (`SnowPlay.cs`)

ใช้ได้ทันทีที่ `world.Snow.On` (`world.SnowPlay = false` คือปิด) ส่งเมาส์หรือนิ้วเข้า `world.Pointer(...)` ทางเดียวกับแมวและของเล่น

| ผู้ใช้ทำ | ได้อะไร |
|---|---|
| ปัดเร็ว ๆ | หิมะฟุ้งเป็นผง |
| ถูช้า ๆ | หิมะรวมเป็นก้อนติดมือ ยิ่งกลิ้งยิ่งใหญ่ |
| โยน | ก้อนหิมะปลิวไป โดนแมวแล้วแมวขาวทั้งตัว วิ่งหนี แล้วสะบัดหิมะออก |
| วางซ้อนกันสามก้อน | ตุ๊กตาหิมะ (`Decor.IsRolled`) แมวเดินมาดู |
| แตะตุ๊กตา / ลาก | โยกตัว แตะสามครั้งติดกันแล้วพัง / ย้ายที่ ปล่อยจากที่สูงแล้วแตก |

- โฮสต์ที่หน้าต่างคลิกทะลุได้ ให้รับการกดเฉพาะเมื่อ `HitTest`, `HitTestToy`, `HitTestSnow` หรือ `HitTestSnowman` เจออะไร
- `CatEventKind.Snow` คือจังหวะที่มือควรรู้สึก `Pitch` เป็นความแรง 0–1 (1 = ตุ๊กตาหิมะเสร็จ)
- เก็บก้อนไว้ไม่เกิน `MaxSnowballs` (6) และตุ๊กตาไม่เกิน `MaxSnowmen` (3) เกินแล้วตัวเก่าสุดกลายเป็นผง ปิดหิมะแล้วทุกอย่างละลาย

## หิมะบนไอคอนและน้ำแข็งที่ขอบจอ

- `world.Snow.Caps = SnowCaps.Front` ให้พื้นที่แบบ `SurfaceKind.Widget` มีหิมะหนาโค้งมนครอบด้านบนเหมือนหมวก แทนกองบาง ๆ `Behind` คือส่วนที่อยู่หลังของชิ้นนั้น (มือถือวาดในวอลเปเปอร์) `Snow.Settled = true` ให้หมวกหิมะขึ้นทันทีเมื่อพื้นที่โผล่มา
- `world.Climbs = true` แมวกระโดดจากชิ้นหนึ่งไปอีกชิ้นได้เรื่อย ๆ ไม่ลงพื้นทุกครั้ง
- `Frost` น้ำแข็งบนขอบจอ: `SetScreen(กว้าง, ล่าง, บน)`, `On`, `Step(dt)`, `Wipe(...)` ภาพอยู่ใน `Pixels` วาดใหม่เมื่อ `Version` เปลี่ยน
- `HomePicture` หาไอคอนและแถบค้นหาจากภาพแคปหน้าจอหลักของมือถือ (`Found`, `At(x, y)`, `Bar(x0, x1, y)`) ทำงานในเครื่อง ไม่อ่านตัวหนังสือ

## โหมดซน (`Mischief.cs`)

แมวเตะเมาส์ไปมาเหมือนลูกบอล แอบกดปุ่ม และปิดแอปที่ผู้ใช้อนุญาต **ปิดอยู่จนกว่าผู้ใช้จะเปิดเอง** เครื่องยนต์ไม่แตะเมาส์หรือปุ่มเอง โฮสต์เป็นคนทำตามที่บอก

```csharp
world.SetCursor(realX, realY);                                 // ตำแหน่งเมาส์จริงทุกเฟรม
world.Mischief.Busy = fullScreen || typedLately || buttonDown; // แมวหยุดทันทีเมื่อเป็น true
world.Step(dt);
if (world.Mischief.Pointer is { } to) MoveMouse(to.X, to.Y);   // เลื่อนอย่างเดียว ห้ามคลิก
foreach (var e in world.DrainEvents()) if (e.Kind == CatEventKind.Prank) Do(e.Target!);
```

- `Pointer` เป็น `null` ทันทีที่ผู้ใช้ขยับเมาส์หรือกดปุ่ม แล้วแมวเว้นไปประมาณ 45 วินาทีถึง 10 นาที (ตาม `Often`)
- ปุ่มที่กดได้ส่งด้วย `SetTargets([new PrankTarget("min:" + hwnd, PrankKind.Minimize, box)])` ชนิด `Press`, `Minimize`, `Close`
- `Close` ใช้ได้เมื่อ `CloseApps = true` และแมวนับถอยหลัง 3 วินาทีก่อน (`Closing`, event `PrankWarning`) ผู้ใช้ห้ามได้ด้วย `Stop()` คลิก หรือลูบแมว
- `Often` 0–1 บอกความถี่ `TryPointer()` / `TryPress()` สำหรับปุ่มลองดู

## เสียง (ปิดไว้ก่อนจนกว่าผู้ใช้จะเปิด เหมือนต้นแบบ)

```csharp
switch (e.Kind)
{
    case CatEventKind.Meow:      Play(SoundSynth.Meow(e.Pitch)); break;    // แคชตาม pitch ปัดเศษทีละ 0.05 ได้
    case CatEventKind.PurrStart: purr.PlayLooping(); break;                // purr = new SoundPlayer(new MemoryStream(SoundSynth.PurrLoop()))
    case CatEventKind.PurrStop:  purr.Stop(); break;
}
```

## ภาษา

ข้อความของเครื่องยนต์เป็นภาษาอังกฤษเป็นค่าเริ่มต้น และเป็นภาษาไทยได้ ข้อความที่เปลี่ยนตามภาษามีดังนี้:
- ป้ายสถานะ (`Cat.StateLabel`)
- ชื่อลาย หมวก สไตล์ (`CatProfile.Labels`) และชื่อชุดสำเร็จรูป (`CatProfile.Outfits`)
- ชื่อสีขน (`Coats`) และชื่อพันธุ์ (`Presets`)
- ชื่อสุ่ม (`Names`)
- ชื่อท่า (`ModelPack.PoseNames`) และชื่อแผ่นภาพ (`ModelTools.GuideSheetTitles`)
- คำพูดในฟองของแมว
- คำเตือนของแพ็ก และบันทึกตอนนำเข้า

วิธีใช้:
- โฮสต์ตั้ง `Lang.Code = "en"` หรือ `"th"` ตามภาษาของแอป ตอนเปิดโปรแกรม (ก่อนสร้างแมว) และทุกครั้งที่ผู้ใช้เปลี่ยนภาษา แล้ววาดรายการในหน้าตั้งค่าใหม่
- ข้อความถูกอ่านใหม่ทุกครั้ง จึงเปลี่ยนทันที ส่วนสีและหน้าตาของแมวไม่ขึ้นกับภาษา
- ชื่อแมวเป็นข้อมูลของผู้ใช้ จึงไม่เปลี่ยนเอง ถ้าจะแปลงชื่อสำเร็จรูปข้ามภาษา ใช้ `CatProfile.NameIn(name, "th")` (ชื่อที่ผู้ใช้ตั้งเองคืนค่าเดิม)
- แพ็กมีชื่อไทยใน `name_th` ได้ ให้แสดง `pack.DisplayName`
- `ModelPack.ThaiNames` และ `ModelTools.GuideSheets` ยังเป็นภาษาไทยเหมือนเดิม
- เทสต์ใช้ `using (Lang.Use("th")) { ... }` ซึ่งเปลี่ยนภาษาเฉพาะงานนั้น ไม่กระทบเทสต์อื่นที่รันพร้อมกัน

## การตั้งค่าและการเก็บข้อมูล

- โปรไฟล์ใช้ JSON คีย์เดียวกับต้นแบบ (`CatProfile.ToJson()` / `FromJson()` ซึ่งรับค่าแปลก ๆ ได้โดยไม่ล้ม)
  - แนะนำให้เก็บเป็น `{"cats":[...], "sel":0}` ที่ `%AppData%\AuraDesk\cats.json`
- หน้าตั้งค่าควรมีครบเหมือนต้นแบบ:
  - สไตล์ สายพันธุ์ (`CatProfile.Presets`) สีขน (`Coats`) ลาย สีต่าง ๆ แถบเลื่อนรูปร่าง
  - ชุดสำเร็จรูป (`CatProfile.Outfits` ใส่ด้วย `profile.Wear(key)`) หมวก ผ้าพันคอ สีชุด (`Acc`) ใช้ได้ทั้งแมววาดด้วยโค้ดและแมวจากแพ็ก
  - ปลอกคอ กระดิ่ง นิสัย 5 ด้าน ชื่อ
  - ปุ่มสุ่ม (`CatProfile.Random()`) ปุ่มรีเซ็ต และนำเข้า/ส่งออก JSON
- ตัวเลือกระดับโลก:
  - `world.Scale` ขนาดแมวทุกตัว
  - `world.FollowCursor` ให้แมวเดินตามเมาส์หรือไม่
  - `world.ReducedMotion` ให้ตั้งเป็น true เมื่อ Windows ปิดภาพเคลื่อนไหว (`SystemParameters.ClientAreaAnimation == false`)
  - `world.MaxJumpUp` ความสูงสูงสุดที่แมวจะเลือกกระโดดขึ้นเอง
- แนะนำให้มีแมวไม่เกิน `CatWorld.MaxCats` (4 ตัว) เหมือนต้นแบบ

## ชีวิตตามเวลา (`DayLife.cs`)

เปิดด้วย `world.DayRhythm = true` แมวใช้เวลาของเครื่อง (`clock` ที่ส่งตอนสร้าง `CatWorld`) แบ่งวันเป็น 5 ช่วง:

| ช่วง | เวลา | แมวทำอะไร | เวลาที่หลับ (วัดจากเทสต์) |
|---|---|---|---|
| เช้า | 06–10 | ตื่นมาบิดขี้เกียจทีละตัว ตัวแรกทักว่า Good morning แล้วชามเติมให้เลย (ถ้าเปิด `AutoFeed`) | 12% |
| กลางวัน | 10–16 | งีบและนอนเล่น | 44% |
| เย็น | 16–20 | คึก วิ่งพล่าน ล่าของเล่น | 14% |
| ค่ำ | 20–23 | หาว เลียขน นวดแป้ง | 27% |
| ดึก | 23–06 | ไปนอนที่เตียงถ้ามี หลับยาว ไม่ร้องเอง ชามเติมช้าลง 4 เท่า | 93% |

- เล่น ให้อาหาร ลูบ และเรียกแมวได้ทุกเวลา
- `world.DayPart` = ช่วงตอนนี้, `CatWorld.DescribeDayPart(part)` = ชื่อและคำอธิบายตามภาษา
- `world.ForcedDayPart = DayPart.Evening` ลองดูช่วงอื่นได้ทันทีจากหน้าตั้งค่า (`null` = กลับไปใช้เวลาจริง ไม่ต้องบันทึกค่านี้)
- `world.ReducedMotion` เปิดอยู่: ไม่มีวิ่งพล่านตอนเย็น

## ประหยัดเครื่อง

- ถ้าแอปที่อยู่หน้าสุดเปิดเต็มจอ (`SHQueryUserNotificationState` คืนค่า `QUNS_BUSY`, `QUNS_RUNNING_D3D_FULL_SCREEN` หรือ `QUNS_PRESENTATION_MODE`)
  ให้ซ่อนแมวและหยุด `Step`
- เมื่อแมวทุกตัวนั่ง หมอบ หรือนอน และไม่มีของเล่น ไม้ตกแมว เลเซอร์ หรือเอฟเฟกต์ `world.SuggestedFps` จะลดเหลือ 20 ให้โฮสต์ลดเฟรมเรตตาม

## โมเดลแมว (แพ็ก .auracat)

แมวเปลี่ยนเป็นภาพเฟรม (sprite) ได้ทีละตัวผ่าน `CatProfile.Model` และ `world.Models`
- เฟรมเก็บแบบย่อในแรม (`FrameList` หนึ่งไบต์ต่อพิกเซลกับตารางสี) แพ็ก 3D ใช้ประมาณ 7 MB และแมวตัวละไม่เกิน 12 MB อ่าน `Frames[i]` ได้สำเนา อย่าอ่านซ้ำในลูปรายพิกเซล
- แพ็กใหญ่ให้โหลดในเธรดเบื้องหลัง แล้วเรียก `pack.Prepare()` ก่อนส่งให้โลก ใส่หมวกครั้งแรกจะได้ไม่สะดุด
- ภาพของแมวใส่หมวกสูงกว่าช่องของแพ็ก `skin.Room` แถว โฮสต์ที่วาดเองต้องใช้ความสูง `pack.CellH + skin.Room`
- รูปแบบไฟล์ กติกาความปลอดภัย และ API: [../MODEL-PACK.md](../MODEL-PACK.md)
- งานฝั่ง Aura Desk: [../../PROMPT-CAT-MODELS.md](../../PROMPT-CAT-MODELS.md)
- สร้างภาพต้นแบบท่าทางและแพ็กตัวอย่างใหม่ด้วย `dotnet run --project tools/CatPet.Snapshots -- --guides <dir>` และ `-- --packs <dir>`

## ส่วนที่ต่างจากต้นแบบ

- รองรับหลายจอ และใช้ขอบหน้าต่างจริงเป็นพื้น เดิมใช้หน้าต่างจำลองในหน้าเว็บ
- กระโดดขึ้นเองได้สูงไม่เกิน `MaxJumpUp` (ค่าเริ่มต้น 600)
- แมวที่หน้าต่างหายจะ**ร่วงลงมา** (ต้นแบบวาร์ปลงพื้นทันที)
- ความเร็วตอนขว้างคำนวณจากประวัติเมาส์ 0.1 วินาทีล่าสุด
- แมวหลายตัวที่มากินข้าวพร้อมกันจะแยกกันไปคนละฝั่งชาม
- ภาพสูง 80 แถว (เดิม 72 แถว) เพื่อไม่ให้หางยาวโดนตัดตอนอุ้มแมว
- ภาพพิกเซลขยายด้วยจำนวนเต็ม จึงอาจใหญ่หรือเล็กลงได้ครึ่งพิกเซลศิลป์ เมื่อสเกลจอไม่ลงตัว เช่น 150%
