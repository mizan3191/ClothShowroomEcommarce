# AI Analysis — সেটআপ ও ব্যবহার

**পেজ:** `/admin/ai-analysis`  
**কোড:** `ClothShowroom.Web\Components\Pages\Admin\AdminAiAnalysis.razor`  
**সার্ভিস:** `ClothShowroom.Web\Services\AiAnalyticsService.cs`  
**টুল:** `ClothShowroom.DataAccess\Managers\AiAnalyticsManager.cs`  
**নীতিমালা:** `docs/AI-Database-Access-Policy.md`

---

## ১. এটা কী

অ্যাডমিন/ম্যানেজার বাংলায় সাধারণ প্রশ্ন লিখবে, আর সিস্টেম **আসল ডেটাবেস** থেকে সমষ্টি (aggregate) এনে উত্তর দেবে।

- AI নিজে থেকে SQL লিখে চালায় না।
- প্রশ্ন আগে একটি নির্দিষ্ট, রিড-অনলি টুলে যায় (`GetSalesSummary`, `GetTopProducts`, `GetStockSnapshot` …)।
- টুল শুধু সংখ্যা ফেরত দেয় — কাস্টমারের নাম, ফোন, ইমেইল, ঠিকানা, পাসওয়ার্ড, ট্রানজেকশন আইডি কখনো নয়।
- AI শুধু সেই সংখ্যাগুলো বাংলায় গুছিয়ে লেখে। **কোনো লেখার (create/update/delete) ক্ষমতা নেই।**
- API key না থাকলেও পেজ কাজ করে — "অফলাইন মোডে" সরাসরি ডেটা থেকে বাংলা উত্তর দেয়।

---

## ২. চালু করা

### ২.১ কনফিগ (`appsettings.json`)

```json
"AI": {
  "Enabled": true,
  "Provider": "Gemini",
  "BaseUrl": "",
  "ApiKey": "",
  "Model": "gemini-3.5-flash-lite",
  "MaxOutputTokens": 1200,
  "TimeoutSeconds": 30,
  "MaxRows": 200,
  "MaxQuestionsPerHour": 60
}
```

### ২.২ API key কোথায় রাখবেন

**appsettings.json-এ আসল key লিখবেন না।** যেকোনো একটি উপায়:

```powershell
# user-secrets — শুধু Development এ লোড হয় (Visual Studio/dotnet run)
dotnet user-secrets set "AI:ApiKey" "YOUR_KEY" --project ClothShowroom.Web

# অথবা environment variable — Production / IIS-এর জন্য
$env:AI__ApiKey = "YOUR_KEY"
```

> ⚠️ IIS/Production-এ `user-secrets` পড়া হয় না। সেখানে environment variable দিন —
> IIS Manager → Configuration Editor → `system.webServer/aspNetCore` → `environmentVariables` →
> `AI__ApiKey` = আপনার key (অথবা `web.config`-এর `aspNetCore` সেকশনে)। বদলানোর পর App Pool recycle করুন।

### ২.৩ প্রোভাইডার

- **Gemini:** `Provider = "Gemini"`, `Model = "gemini-3.5-flash-lite"` (অথবা আপনার অ্যাকাউন্টে থাকা মডেল)। `BaseUrl` **খালি** রাখলে অফিসিয়াল Google endpoint ব্যবহার হয়।
- **লোকাল/প্রক্সি সার্ভার:** `BaseUrl`-এ সেটির URL দিন (যেমন `http://localhost:5169`); সার্ভারটি চালু না থাকলে AI সংযোগ ব্যর্থ হবে এবং উত্তর অফলাইন মোডে আসবে। সার্ভারটি Gemini `generateContent` API নকল করলে `Provider = "Gemini"` রাখুন, OpenAI-compatible হলে `Provider = "OpenAI"` দিন।
- **OpenAI-compatible** (OpenAI, Groq, OpenRouter, লোকাল): `Provider = "OpenAI"`, `BaseUrl = "https://api.openai.com/v1"` (বা নিজের), `Model = "..."`।
- **শুধু অফলাইন:** `ApiKey` খালি রাখুন বা `Provider = "None"`। সব হিসাব আসল ডেটা থেকেই আসবে, শুধু AI-এর ভাষা-সাজানো বন্ধ থাকবে।

`Enabled = false` করলে পুরো পেজ বন্ধ হয়ে যাবে এবং কোনো AI কল হবে না।

---

## ৩. কে ঢুকতে পারবে

- নতুন পেজ key: **`ai-analysis`** (`StaffPages.AiAnalysis`)।
- **Admin** স্বয়ংক্রিয়ভাবে সব পেজ পায়।
- **Manager**-এর ডিফল্ট তালিকায় নতুন যোগ করা হয়েছে, আর `AiAnalysisPageAccess` মাইগ্রেশন চালালে **আগের তৈরি করা Manager অ্যাকাউন্টেও** স্বয়ংক্রিয়ভাবে যোগ হবে (অ্যাপ চালু হলে মাইগ্রেশন নিজেই Applied হয়)।
- Cashier ডিফল্টে পাবে না; দরকার হলে `/admin/users` → সেই ইউজার → Page Access → **AI Analysis** টিক দিন।
- পেজ অনুমতি **লগইনের সময় কুকিতে** বসে। তাই অনুমতি বদলানোর পর সংশ্লিষ্ট ইউজারকে একবার **Sign Out → আবার Sign In** করতে হবে।

---

## ৪. যা জিজ্ঞাসা করা যায়

| বিষয় | উদাহরণ |
|---|---|
| বিক্রি | "আজ কত টাকা বিক্রি হলো?", "এই মাসের লাভ কত?" |
| নির্দিষ্ট প্রোডাক্টের বিক্রি | "Panjabi koto guli bikri hoyeche?", "Premium Ribbed Turtleneck Sweater-এর বিক্রি কত?" |
| টপ প্রোডাক্ট | "এই মাসে টপ ৫টি প্রোডাক্ট কী?", "সবচেয়ে বেশি বিক্রি কোনটা?" |
| স্টক | "কোন সাইজের স্টক কম?", "কতগুলো স্টক শেষ?" |
| অর্ডার | "গত ৭ দিনে কত অর্ডার এসেছে?", "সবচেয়ে ব্যস্ত দিন কোনটা?" |
| অর্ডারের অবস্থা | "ডেলিভারির জন্য কত অর্ডার প্রস্তুত?", "এখন কত অর্ডার শিপড?", "আজকে কত অর্ডার প্যাক/শিপ/ডেলিভার হয়েছে?" |
| বাতিল | "এই মাসে কত অর্ডার বাতিল হয়েছে?" |
| পেমেন্ট | "বিকাশে কত টাকা এসেছে?", "পেমেন্ট মিক্স দেখাও" |
| কাস্টমার | "এই মাসে নতুন কতজন কাস্টমার?", "রিপিট কাস্টমার কতজন?" |
| সার্চ | "মানুষ কী কী সার্চ করছে?", "কোন সার্চে ফল পাওয়া যায় না?" |

**সময়কাল** নিজে বলতে পারেন ("আজ", "গত ৭ দিন", "এই মাস", "গত মাস", "গত ৩০ দিন")। না বললে পেজের উপরের সময়-চিপ ব্যবহার হবে; সেটাও না থাকলে শেষ ৩০ দিন ধরা হবে এবং উত্তরে সেটি লেখা থাকবে।

**বাংলা, English বা Banglish — তিনভাবেই লিখতে পারেন।** যেমন: `ei mash e top 5 product ki?`, `aj koto taka bikri holo?`, `stock kom kothay?`।

**নির্দিষ্ট প্রোডাক্ট/ক্যাটাগরি ধরেও প্রশ্ন করা যায়।** নামের পুরো বা আংশিক রূপ লিখুন (যেভাবে প্রোডাক্ট পেজে আছে, সাধারণত English) — যেমন `Women's Three Piece stock koto?`, `Three Piece-এর স্টক দেখাও`, `Premium Panjabi কত আছে?`। তখন AI শুধু ওই প্রোডাক্ট/ক্যাটাগরির ভ্যারিয়েন্ট, স্টক ও মূল্য দেখাবে — পুরো ক্যাটালগের নয়। একইভাবে **বিক্রিও** জিজ্ঞেস করা যায় — `Panjabi koto guli bikri hoyeche?`, `Premium Ribbed Turtleneck Sweater-এর বিক্রি কত?` — তখন শুধু ওই প্রোডাক্টের ইউনিট, বিক্রয়মূল্য, অর্ডার সংখ্যা ও (ক্রয় খরচ থাকলে) লাভ দেখাবে, পুরো শোরুমের নয়। নাম না মিললে "পাওয়া যায়নি" বলবে, বানিয়ে বলবে না।

**বানান ভুল হলেও সমস্যা নেই।** AI স্টোরফ্রন্ট সার্চের মতো একই ম্যাচিং ব্যবহার করে — প্রোডাক্টের `SearchKeywords` (সমার্থক শব্দ, বাংলা/বাংলিশ বানান) ও টাইপো-টলারেন্ট মিলিয়ে দেখে। যেমন `panzabi`, `premum coton panjabi`, `three peice`, `shart` — সবই সঠিক প্রোডাক্টে পৌঁছায়।

---

## ৫. যা কখনো করা যাবে না

- কাস্টমারের নাম, ফোন, ইমেইল, ঠিকানা, IP, পাসওয়ার্ড, ট্রানজেকশন আইডি — **না**।
- অর্ডার/স্টক/পেমেন্ট **বদলানো, বাতিল করা, রিফান্ড** — **না**।
- চ্যাটের ব্যক্তিগত কথা — **না**।
- ডেটা না থাকলে "কোনো ডেটা পাওয়া যায়নি" বলবে; বানিয়ে বলবে না।

নিষিদ্ধ প্রশ্ন করলে AI উত্তর দেবে:
> "এই তথ্যে আমার অ্যাক্সেস নেই। … শুধু অনুমোদিত স্টাফ প্যানেল থেকে দেখা যাবে।"

---

## ৬. অডিট

প্রতিটি প্রশ্ন `AuditLogs`-এ যায়:

- `EntityName = "AiQuery"`, `Action = READ` (বা `DENIED`)
- কে জিজ্ঞাসা করেছে (`UserId`), কোন টুল, কত সারি, কত সময়, AI সারাংশ ব্যবহার হয়েছে কি না।

দেখতে: `/admin/audit-logs` → "AiQuery" খুঁজুন। এতে কোনো কাঁচা কাস্টমার সারি বা গোপন কী সংরক্ষণ হয় না।

---

## ৭. নিরাপত্তার অতিরিক্ত স্তর (ঐচ্ছিক)

অ্যাপ এখন সরাসরি EF Core দিয়ে শুধু **aggregate query** চালায়, তাই আলাদা DB ইউজার ছাড়াও নিরাপদ। ভবিষ্যতে যদি কাঁচা SQL/ভিউ ব্যবহার করেন, তাহলে `docs/sql/ai-readonly-views.sql` চালিয়ে:

1. `ai` স্কিমার শুধু-approved ভিউ বানান,
2. `ai_reader` নামে আলাদা read-only লগইন/ইউজার বানান,
3. `dbo`-তে তার `SELECT` নিষিদ্ধ করে শুধু `ai` স্কিমায় অনুমতি দিন।

এতে AI কখনো `Users`, `CustomerAccounts`, `ChatMessages`, `StoredImages` বা অন্যান্য সংবেদনশীল টেবিল পড়তে পারবে না।

---

## ৮. সমস্যা হলে

| লক্ষণ | কারণ / সমাধান |
|---|---|
| "অফলাইন মোড (AI কী নেই)" | `AI:ApiKey` সেট করা হয়নি। অফলাইনেও উত্তর আসবে, শুধু AI-এর ভাষা-সাজানো বন্ধ। |
| "AI বন্ধ আছে" | `AI:Enabled = false`। |
| "এক ঘণ্টায় সর্বোচ্চ …" | রেট লিমিট। `AI:MaxQuestionsPerHour` বাড়ান বা একটু অপেক্ষা করুন। |
| "AI সংযোগ পাওয়া যায়নি" | key/model/বেস URL ভুল, কোটা শেষ, অথবা ইন্টারনেট নেই। উত্তর তবু আসল ডেটা থেকেই আসবে। |
| পেজে "Access denied" | `/admin/users` → Page Access → AI Analysis টিক দিন (Manager/Cashier)। |
| সংখ্যা মিলছে না | উপরের সময়-চিপ ও হিসেবে দেখানো "সময়কাল" মিলিয়ে নিন। Cancelled অর্ডার আয়/লাভে ধরা হয় না। |
