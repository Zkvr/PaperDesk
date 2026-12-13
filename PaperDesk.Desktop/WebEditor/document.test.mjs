import test from 'node:test'
import assert from 'node:assert/strict'
import { getSchema, mergeAttributes } from '@tiptap/core'
import { EditorState, TextSelection } from '@tiptap/pm/state'
import { splitBlock, joinBackward } from '@tiptap/pm/commands'
import { createDocumentCodec } from './document.mjs'

const id = '69d6d866-d8c3-4c45-a86e-7ed9690357d1'
const codec = createDocumentCodec('test-session')
const schema = getSchema(codec.extensions)
const picture = { id, anchor: 1, mode: 'inline', x: .18, y: .14, width: .6 }

test('very long plain text retains every character even when the Markdown lexer exhausts its stack', () => {
  const text = 'x'.repeat(14 * 1024 * 1024 - 1)
  const document = codec.read(text, [])
  schema.nodeFromJSON(document).check()
  assert.equal(codec.write(document, []).body === text, true)
  const lines = Array(14 * 1024).fill('x'.repeat(1023)).join('\n')
  const split = codec.read(lines, [])
  schema.nodeFromJSON(split).check()
  assert.equal(codec.write(split, []).body === lines, true)
})

test('inherited event handlers cannot become editor DOM attributes', () => {
  const input = JSON.parse('{"__proto__":{"onerror":"qa-canary","src":"x-qa:canary"},"class":"paper"}')
  const attributes = mergeAttributes(input)
  assert.equal(attributes.class, 'paper')
  assert.equal('onerror' in attributes, false)
  assert.equal('src' in attributes, false)
})

test('legacy table, task and spoiler remain editable around an existing attachment', () => {
  const body = '| Имя | План |\n| --- | --- |\n| А | Б |\n\n- [x] Готово\n\n:::spoiler Текст\nВнутри\n:::\n\nПосле'
  const document = codec.read(body, [picture])
  const model = schema.nodeFromJSON(document)
  model.check()
  assert.deepEqual(document.content.map(node => node.type), ['table', 'image', 'taskList', 'details', 'paragraph'])
  const saved = codec.write(document, [picture])
  assert.doesNotMatch(saved.body, /test-session|pdimg/)
  assert.match(saved.body, /:::spoiler Текст\nВнутри\n:::/)
  assert.deepEqual(codec.read(saved.body, saved.images), document)
})

test('ProseMirror Enter and Backspace insert and remove a paragraph before an image', () => {
  const doc = schema.nodeFromJSON(codec.read('До\n\nПосле', [{ ...picture, anchor: 2 }]))
  const endOfFirst = doc.firstChild.nodeSize - 1
  let state = EditorState.create({ doc, selection: TextSelection.create(doc, endOfFirst) })
  assert.equal(splitBlock(state, tr => { state = state.apply(tr) }), true)
  const inserted = codec.write(state.doc.toJSON(), [picture])
  assert.ok(inserted.images[0].anchor > 2, 'Enter must move the image down')
  assert.equal(joinBackward(state, tr => { state = state.apply(tr) }), true)
  const removed = codec.write(state.doc.toJSON(), [picture])
  assert.equal(removed.images[0].anchor, 2, 'Backspace must remove the empty space')
})

test('older checkbox markers and empty tasks open as editable task items', () => {
  const source = '☐ First\n☑ Done\n- [ ]\n\n```\n☑ literal\n```'
  const document = codec.read(source, [])
  schema.nodeFromJSON(document).check()
  const [tasks, code] = document.content
  assert.deepEqual(tasks.content.map(item => item.attrs.checked), [false, true, false])
  assert.equal(code.content[0].text, '☑ literal')
  const saved = codec.write(document, [])
  assert.deepEqual(codec.read(saved.body, []), document)
})

test('editing another paragraph preserves absolute and relative Markdown links', () => {
  const body = '[Agenda](https://example.com/agenda "Today") and [Draft](../draft.md)'
  const document = codec.read(body, [])
  document.content.push({ type: 'paragraph', content: [{ type: 'text', text: 'New paragraph' }] })
  const saved = codec.write(document, []).body
  assert.ok(saved.includes(body))
  assert.match(saved, /New paragraph/)
})

test('an imported Markdown image reference stays intact without becoming an attachment', () => {
  const source = 'See ![Diagram](https://example.com/diagram.png "Draft") for details.'
  const document = codec.read(source, [])
  schema.nodeFromJSON(document).check()
  const saved = codec.write(document, [])
  assert.equal(saved.body, source)
  assert.deepEqual(saved.images, [])
})

test('image edits respect ownership and can be reversed independently of Markdown changes', async () => {
  const { attachmentDelta, acceptsAttachments, sameText } = await import('./attachments.mjs')
  const known = new Map([[id, picture]])
  const original = schema.nodeFromJSON(codec.read('Before\n\nAfter', [{ ...picture, anchor: 2 }]))
  const removed = EditorState.create({ doc: original }).tr.delete(original.firstChild.nodeSize, original.firstChild.nodeSize + 1).doc
  assert.ok(acceptsAttachments(removed, known, 8))
  assert.ok(sameText(original, removed))
  const state = EditorState.create({ doc: removed })
  const replacement = state.tr.insertText('New', 1).doc
  assert.equal(sameText(original, replacement), false)
  const restored = codec.write(original.toJSON(), [picture])
  const empty = codec.write(removed.toJSON(), [picture])
  assert.deepEqual(attachmentDelta(restored.images, empty.images), { removed: [id], restored: [] })
  assert.deepEqual(attachmentDelta(empty.images, restored.images), { removed: [], restored: [id] })
  assert.equal(acceptsAttachments(original, new Map(), 8), false)
  assert.equal(acceptsAttachments(original, known, 0), false)
  const duplicate = EditorState.create({ doc: original }).tr.insert(0, original.child(1)).doc
  assert.equal(acceptsAttachments(duplicate, known, 8), false)
})
