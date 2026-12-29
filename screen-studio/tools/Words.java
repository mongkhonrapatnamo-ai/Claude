import java.nio.file.*; import java.text.BreakIterator; import java.util.*;
/** Turns scenes/words.tsv and icons.tsv into the files both prototypes read. Long Thai texts get invisible word breaks. */
class Words {
    static String q(String s) { return "\"" + s.replace("\\", "\\\\").replace("\"", "\\\"") + "\""; }
    static String thai(String s) {
        if (s.length() < 14) return s;
        BreakIterator b = BreakIterator.getLineInstance(new Locale("th")); b.setText(s); StringBuilder o = new StringBuilder(); int a = b.first();
        for (int e = b.next(); e != BreakIterator.DONE; a = e, e = b.next()) { String w = s.substring(a, e); o.append(w); if (e < s.length() && !w.endsWith(" ")) o.append('\u200b'); }
        return o.toString();
    }
    public static void main(String[] a) throws Exception {
        List<String> w = new ArrayList<>(), i = new ArrayList<>(); Set<String> seen = new HashSet<>();
        for (String l : Files.readAllLines(Path.of(a[0], "words.tsv"))) { String[] p = l.split("\t"); if (p.length != 3 || !seen.add(p[0])) throw new Exception("words: " + l); w.add(q(p[0]) + ":[" + q(p[1]) + "," + q(thai(p[2])) + "]"); }
        for (String l : Files.readAllLines(Path.of(a[0], "icons.tsv"))) { String[] p = l.split("\t"); i.add(q(p[0]) + ":" + q(p[1])); }
        Files.writeString(Path.of(a[1], "words.json"), "{" + String.join(",\n", w) + "}\n"); Files.writeString(Path.of(a[1], "icons.json"), "{" + String.join(",\n", i) + "}\n");
        System.out.println(w.size() + " words, " + i.size() + " icons");
    }
}
