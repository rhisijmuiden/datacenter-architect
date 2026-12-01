// Keep only the head of a Quaternius modular character (with its skeleton), as an extra face/hair style
// that World/People.cs swaps onto other outfits of the same build. No animations: the body plays them.
import { NodeIO } from '@gltf-transform/core';
import { prune, dedup } from '@gltf-transform/functions';
const [,, src, dst] = process.argv;
const io = new NodeIO();
const doc = await io.read(src);
const root = doc.getRoot();
for (const n of root.listNodes()) if (n.getMesh() && !n.getName().endsWith('_Head')) n.dispose();
for (const a of root.listAnimations()) a.dispose();
await doc.transform(dedup(), prune());
await io.write(dst, doc);
