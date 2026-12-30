import java.nio.file.*; import java.text.BreakIterator; import java.util.*;
/**
 * Thai is written without spaces between words. This puts an invisible mark (U+200B) wherever a line may end:
 * java tools/Breaks.java engine/words/words.tsv engine/words/ready.tsv
 */
class Breaks {
    static String thai(String s) {
        if (s.length() < 14) return s;
        BreakIterator b = BreakIterator.getLineInstance(new Locale("th")); b.setText(s); StringBuilder o = new StringBuilder(); int a = b.first();
        for (int e = b.next(); e != BreakIterator.DONE; a = e, e = b.next()) { String w = s.substring(a, e); o.append(w); if (e < s.length() && !w.endsWith(" ")) o.append('\u200b'); }
        return o.toString();
    }
    public static void main(String[] a) throws Exception {
        List<String> w = new ArrayList<>(); Set<String> seen = new HashSet<>();
        for (String l : Files.readAllLines(Path.of(a[0]))) {
            if (l.isBlank()) continue;
            String[] p = l.split("\t"); if (p.length != 3 || !seen.add(p[0])) throw new Exception("words: " + l); w.add(p[0] + "\t" + p[1] + "\t" + thai(p[2]));
        }
        Files.writeString(Path.of(a[1]), String.join("\n", w) + "\n"); System.out.println(w.size() + " words");
    }
}
