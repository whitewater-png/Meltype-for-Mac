#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""Zenzai のモデルを、zenz-v3.2-small と genmai-90M の重みの平均で作る (要件 193)。

  python3 tools/mix-zenz-model.py --zenz ggml-model-Q5_K_M.gguf --genmai model.safetensors --quantize <llama.cpp>/build/bin/llama-quantize --out mixed.gguf

genmai-90M は zenz-v3.2-small を元に学習し直したモデルなので、形・語彙・プロンプトが同じで、同じ名前の重みどうしを平均できる。
入力は次の 2 つに固定する (違うファイルなら止まる)。取得はしない:
  https://huggingface.co/Miwa-Keita/zenz-v3.2-small-gguf/resolve/c67e03e07d215c869f591b274c1631170d3e11fe/ggml-model-Q5_K_M.gguf
  https://huggingface.co/subdiox/genmai-90M/resolve/v1.0.0/model.safetensors
できたモデルのライセンスは CC BY-SA 4.0。genmai-90M が CC BY-SA 4.0 で、zenz-v3.2-small は配布元の表示が食い違うので CC BY-SA 4.0 として扱う (要件 047)。
著作者と、平均した改変版であることは GGUF の中にも書く。numpy・gguf・safetensors (numpy 2.5.3 は Python 3.12 以上) と、llama.cpp の llama-quantize が要る。
同じ版の道具でも、Mac (arm64) と Linux (x86-64) では量子化の丸めが少し違い、SHA-256 が変わる。配るのは Mac で作って Mac で測ったファイル (要件 193)。
"""
import argparse, hashlib, os, subprocess, sys

ZENZ_SHA = '29c223d4c23327b80fd13ebb5ab2555057a46317997d5da391584ffbef0db673'
GENMAI_SHA = '537a4f57d815e7cee8aa179b7196683597469d216a0686ac67a78d197d4a05b1'
# GGUF の重みの名前 → safetensors の名前。c_attn・c_proj・c_fc は GPT-2 の Conv1D なので、縦横を入れ替える
BLOCK = {'attn_norm': 'ln_1', 'ffn_norm': 'ln_2', 'attn_qkv': 'attn.c_attn', 'attn_output': 'attn.c_proj',
         'ffn_up': 'mlp.c_fc', 'ffn_down': 'mlp.c_proj'}


def sha256(path):
    digest = hashlib.sha256()
    with open(path, 'rb') as f:
        for block in iter(lambda: f.read(1 << 20), b''):
            digest.update(block)
    return digest.hexdigest()


def genmai_name(name):
    """GGUF の名前に当たる (safetensors の名前, 縦横を入れ替えるか)。"""
    if name in ('token_embd.weight', 'output.weight'):   # 出力の重みは、入力の埋め込みと同じものを使う
        return 'wte.weight', False
    if name == 'position_embd.weight':
        return 'wpe.weight', False
    if name.startswith('output_norm.'):
        return 'ln_f.' + name.split('.')[1], False
    _, layer, part, kind = name.split('.')
    return f'h.{layer}.{BLOCK[part]}.{kind}', kind == 'weight' and not part.endswith('norm')


def main():
    p = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    p.add_argument('--zenz', required=True)
    p.add_argument('--genmai', required=True)
    p.add_argument('--ratio', type=float, default=0.3, help='genmai の割合 (既定 0.3)')
    p.add_argument('--quantize', required=True, help='llama.cpp の llama-quantize')
    p.add_argument('--out', required=True)
    a = p.parse_args()
    if not 0 < a.ratio < 1:
        sys.exit('--ratio は 0 より大きく 1 より小さい数にしてください')
    for path, want in ((a.zenz, ZENZ_SHA), (a.genmai, GENMAI_SHA)):
        if sha256(path) != want:
            sys.exit(f'SHA-256 が決めた値と違うので止めます: {path}')

    import gguf
    import numpy as np
    from safetensors import safe_open

    reader = gguf.GGUFReader(a.zenz)
    genmai = safe_open(a.genmai, 'np')
    prefix = 'transformer.' if 'transformer.wte.weight' in genmai.keys() else ''
    temporary = a.out + '.f32'
    writer = gguf.GGUFWriter(temporary, 'gpt2')
    replaced = {
        'general.name': f'zenz-v3.2-small + genmai-90M v1.0.0 ({1 - a.ratio:.0%} / {a.ratio:.0%})',
        'general.license': 'cc-by-sa-4.0',
        'general.author': 'Miwa Keita (zenz-v3.2-small), subdiox (genmai-90M)',
        'general.description': 'Weighted average of https://huggingface.co/Miwa-Keita/zenz-v3.2-small-gguf and '
                               'https://huggingface.co/subdiox/genmai-90M (v1.0.0), made for Meltype for Mac.',
    }
    # 量子化の種類と版は llama-quantize が書く
    skipped = {'general.architecture', 'general.file_type', 'general.quantization_version', 'general.organization', *replaced}
    for key, field in reader.fields.items():
        if key.startswith('GGUF.') or key in skipped:
            continue
        if field.types[0] == gguf.GGUFValueType.ARRAY:
            writer.add_array(key, field.contents())
        else:
            writer.add_key_value(key, field.contents(), field.types[0])
    for key, value in replaced.items():
        writer.add_string(key, value)
    for tensor in reader.tensors:
        shape = [int(n) for n in tensor.shape]
        while len(shape) > 1 and shape[-1] == 1:   # 1 次元の重みにも 1 が並ぶ
            shape.pop()
        zenz = gguf.quants.dequantize(tensor.data, tensor.tensor_type).astype(np.float32).reshape(shape[::-1])
        name, transpose = genmai_name(tensor.name)
        other = genmai.get_tensor(prefix + name).astype(np.float32)
        if transpose:
            other = other.T
        if zenz.shape != other.shape:
            sys.exit(f'形が違うので混ぜられません: {tensor.name} {zenz.shape} {other.shape}')
        writer.add_tensor(tensor.name, np.ascontiguousarray((1 - a.ratio) * zenz + a.ratio * other, dtype=np.float32))
    writer.write_header_to_file()
    writer.write_kv_data_to_file()
    writer.write_tensors_to_file()
    writer.close()
    try:
        subprocess.run([a.quantize, temporary, a.out, 'Q5_K_M'], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
    except subprocess.CalledProcessError as e:
        sys.exit(f'llama-quantize が失敗しました ({e.returncode}):\n{e.stderr[-2000:]}')
    finally:
        os.remove(temporary)
    print(f'{a.out}: {os.path.getsize(a.out)} バイト、SHA-256 {sha256(a.out)}')


if __name__ == '__main__':
    main()
