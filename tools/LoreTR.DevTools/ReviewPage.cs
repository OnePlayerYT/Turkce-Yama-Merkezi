using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Kör karşılaştırma sayfası (yerel HTML). Model adları harflerle gizlenir; eşleme ayrı dosyada tutulur
/// (review-key.json). İngilizce kaynak metin içerdiği için YALNIZCA yerelde açılır, yayımlanmaz.
/// Puanlar tarayıcıda saklanır ve "Dışa aktar" ile JSON olarak indirilir.
/// </summary>
internal static class ReviewPage
{
    public static string Build(string root, SourceStore src, List<SourceEntry> sample, List<string> models, int seed)
    {
        var glossary = GlossaryBuilder.Load(root);
        var rnd = new Random(seed);
        var letters = models.OrderBy(_ => rnd.Next()).ToList();
        var key = letters.Select((m, i) => (Letter: ((char)('A' + i)).ToString(), Model: m)).ToList();
        string dir = Path.Combine(root, "work", "pilot");
        File.WriteAllText(Path.Combine(dir, "review-key.json"), JsonSerializer.Serialize(key.ToDictionary(k => k.Letter, k => k.Model), Json.Pretty));
        var outputs = key.ToDictionary(k => k.Letter, k =>
        {
            string p = Translator.OutPath(root, k.Model);
            return File.Exists(p) ? Jsonl.Read<TranslationEntry>(p).ToDictionary(t => t.K) : [];
        });

        var sb = new StringBuilder();
        sb.Append("""
<!doctype html><html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>LoreTR Kör Değerlendirme</title><style>
:root{--bg:#121212;--card:#1c1b19;--ink:#e9e4d8;--mute:#9b9384;--gold:#c9a24a;--red:#9b3b2f;--ok:#5c8a4a;--line:#2e2b26}
body{margin:0;background:var(--bg);color:var(--ink);font:15px/1.5 system-ui,Segoe UI,sans-serif}
header{position:sticky;top:0;background:#0d0d0c;border-bottom:1px solid var(--line);padding:12px 16px;z-index:2}
h1{font-size:18px;margin:0 0 6px;color:var(--gold)} .wrap{max-width:1180px;margin:0 auto;padding:16px}
.card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:14px;margin:14px 0}
.meta{color:var(--mute);font-size:12px} .src{white-space:pre-wrap;background:#0f0f0e;border-radius:6px;padding:8px;margin:8px 0}
.ph{color:#7fb3d5} .tok{color:var(--gold)} details{color:var(--mute);font-size:13px}
.out{border-top:1px dashed var(--line);padding:8px 0} .lbl{font-weight:700;color:var(--gold);margin-right:6px}
.txt{white-space:pre-wrap} .raw{white-space:pre-wrap;color:var(--mute);font-size:12px;display:none}
.qa{display:inline-block;font-size:11px;padding:1px 6px;border-radius:8px;margin:2px;background:#3a2a20}
.qa.k{background:var(--red)} .row{display:flex;gap:6px;flex-wrap:wrap;align-items:center;margin-top:4px}
button,label{font:inherit} .s button{background:#26241f;color:var(--ink);border:1px solid var(--line);border-radius:6px;padding:2px 9px;cursor:pointer}
.s button.on{background:var(--gold);color:#111} .f label{font-size:12px;color:var(--mute);margin-right:8px}
#sum{font-size:13px;color:var(--mute)} .tools button{background:var(--gold);border:0;border-radius:6px;padding:5px 10px;cursor:pointer;margin-right:6px}
</style></head><body><header><h1>LoreTR — Kör Model Değerlendirmesi</h1>
<div class="meta">Model adları gizli (A, B, C …). Her çeviriye 1–5 puan verin; sorun varsa işaretleyin. Ölçütler: anlam doğruluğu ·
dil bilgisi · doğallık · FromSoftware atmosferi · Souls terminolojisi · karakterin konuşma biçimi · edebi kalite · terim tutarlılığı ·
teknik bütünlük. Terimler İngilizce biçimle gösterilir (Türkçe karşılıklar henüz onaylanmadı).</div>
<div class="row tools"><button onclick="exp()">Puanları dışa aktar (JSON)</button><button onclick="tog()">Belirteçli ham metni göster/gizle</button><span id="sum"></span></div>
</header><div class="wrap">
""");
        string[] flags = ["anlam", "dilbilgisi", "doğallık", "atmosfer", "terim", "teknik"];
        foreach (SourceEntry e in sample)
        {
            string ctx = JsonSerializer.Serialize(src.Context(e), Json.Pretty);
            sb.Append($"<div class=\"card\" data-k=\"{H(e.K)}\"><div class=\"meta\">{H(Categories.Info(e.Category).Label)} · {H(e.K)} · paket {e.Package}</div>");
            sb.Append($"<div class=\"src\">{Mark(H(e.Src))}</div>");
            if (ctx.Length > 4) sb.Append($"<details><summary>bağlam</summary><pre>{H(ctx)}</pre></details>");
            foreach (var (letter, _) in key)
            {
                outputs[letter].TryGetValue(e.K, out TranslationEntry? t);
                string shown;
                try { shown = t == null || t.T == "" ? "(yanıt yok)" : TermTokens.Render(t.T, glossary, _ => false); }
                catch (Exception ex) { shown = "(belirteç hatası: " + ex.Message + ")"; }
                sb.Append($"<div class=\"out\" data-l=\"{letter}\"><span class=\"lbl\">{letter}</span><span class=\"txt\">{Mark(H(shown))}</span>");
                if (t?.T is { Length: > 0 } raw) sb.Append($"<div class=\"raw\">{Mark(H(raw))}</div>");
                if (t?.Qa != null) foreach (string q in t.Qa) sb.Append($"<span class=\"qa{(q.StartsWith("Kritik") ? " k" : "")}\">{H(q)}</span>");
                sb.Append("<div class=\"row\"><span class=\"s\">");
                for (int s = 1; s <= 5; s++) sb.Append($"<button data-s=\"{s}\">{s}</button>");
                sb.Append("</span><span class=\"f\">");
                foreach (string f in flags) sb.Append($"<label><input type=\"checkbox\" data-f=\"{f}\">{f}</label>");
                sb.Append("</span></div></div>");
            }
            sb.Append("</div>");
        }
        sb.Append("""
</div><script>
const KEY='loretr-review-v1';let st={};try{st=JSON.parse(localStorage.getItem(KEY)||'{}')}catch(e){}
function save(){try{localStorage.setItem(KEY,JSON.stringify(st))}catch(e){};sum()}
document.querySelectorAll('.card').forEach(c=>{const k=c.dataset.k;c.querySelectorAll('.out').forEach(o=>{const l=o.dataset.l;
 const cur=((st[k]||{})[l])||{};o.querySelectorAll('.s button').forEach(b=>{if(cur.s==b.dataset.s)b.classList.add('on');
  b.onclick=()=>{st[k]=st[k]||{};st[k][l]=st[k][l]||{};st[k][l].s=+b.dataset.s;o.querySelectorAll('.s button').forEach(x=>x.classList.toggle('on',x===b));save()}});
 o.querySelectorAll('input[data-f]').forEach(i=>{i.checked=(cur.f||[]).includes(i.dataset.f);i.onchange=()=>{st[k]=st[k]||{};st[k][l]=st[k][l]||{};
  st[k][l].f=[...o.querySelectorAll('input[data-f]:checked')].map(x=>x.dataset.f);save()}})})});
function sum(){const a={};for(const k in st)for(const l in st[k]){if(!st[k][l].s)continue;a[l]=a[l]||[0,0];a[l][0]+=st[k][l].s;a[l][1]++}
 document.getElementById('sum').textContent=Object.keys(a).sort().map(l=>l+': '+(a[l][0]/a[l][1]).toFixed(2)+' ('+a[l][1]+')').join(' · ')}
function exp(){const b=new Blob([JSON.stringify(st,null,1)],{type:'application/json'});const u=URL.createObjectURL(b);const x=document.createElement('a');
 x.href=u;x.download='loretr-degerlendirme.json';x.click();URL.revokeObjectURL(u)}
let raw=false;function tog(){raw=!raw;document.querySelectorAll('.raw').forEach(r=>r.style.display=raw?'block':'none')}
sum();
</script></body></html>
""");
        string path = Path.Combine(dir, "review.html");
        File.WriteAllText(path, sb.ToString());
        return path;
    }

    private static string H(string s) => WebUtility.HtmlEncode(s);

    private static string Mark(string html) =>
        Regex.Replace(Regex.Replace(html, @"&lt;\?.*?\?&gt;", m => $"<span class=\"ph\">{m.Value}</span>"),
            @"\{\{T:[^}]+\}\}", m => $"<span class=\"tok\">{m.Value}</span>");
}
