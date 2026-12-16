// A form made from a schema of the OpenAPI document. A real frontend would generate its client and its validation
// from openapi/openapi.json when it is built (Orval, Hey API, ...); reading the document here keeps the sample free
// of a frontend toolchain and shows the same thing: the rules are written once, in the validator.

/** The attributes of an input that do what the schema says. */
export function constraints(schema, required) {
  const type = [schema.type].flat().find(name => name !== 'null');
  if (type === 'boolean') return { type: 'checkbox' };

  const result = { type: schema.format === 'email' ? 'email' : type === 'integer' || type === 'number' ? 'number' : 'text' };
  if (required) result.required = true;
  if (schema.minLength > 1) result.minLength = schema.minLength;
  if (schema.maxLength !== undefined) result.maxLength = schema.maxLength;
  if (schema.pattern) result.pattern = schema.pattern;
  if (schema.minimum !== undefined) result.min = schema.minimum;
  if (schema.maximum !== undefined) result.max = schema.maximum;
  return result;
}

/** The value of an input as the schema wants it; an empty optional field is not sent. */
export function read(input, schema) {
  const type = [schema.type].flat().find(name => name !== 'null');
  if (type === 'boolean') return input.checked;
  if (type === 'array') return input.value.split(',').map(item => item.trim()).filter(Boolean);
  if (input.value === '') return undefined;
  return type === 'integer' || type === 'number' ? Number(input.value) : input.value;
}

async function start() {
  const form = document.getElementById('form');
  const result = document.getElementById('result');

  const response = await fetch('/openapi/v1.json');
  if (!response.ok) {
    result.textContent = `The document is not served in this environment (${response.status}).`;
    return;
  }

  const schema = (await response.json()).components.schemas.RegisterGuest;
  const fields = {};
  for (const [name, property] of Object.entries(schema.properties)) {
    const label = document.createElement('label');
    const hint = document.createElement('small');
    const input = document.createElement('input');
    const error = document.createElement('span');
    const limits = constraints(property, schema.required?.includes(name));

    Object.assign(input, limits, { name });
    hint.textContent = property.description ?? '';
    error.className = 'error';
    const rules = document.createElement('code');
    rules.textContent = Object.entries(limits).map(([key, value]) => `${key}=${value}`).join('  ');
    label.append(name, hint, input, rules, document.createElement('br'), error);
    form.append(label);
    fields[name] = { input, error, property };
  }

  const skip = document.createElement('label');
  const skipInput = Object.assign(document.createElement('input'), { type: 'checkbox' });
  skip.append(skipInput, ' Send without checking, to see the answer of the server');
  skipInput.addEventListener('change', () => { form.noValidate = skipInput.checked; });
  form.append(skip, Object.assign(document.createElement('button'), { textContent: 'Register' }));

  form.addEventListener('submit', async event => {
    event.preventDefault();
    const body = {};
    for (const [name, field] of Object.entries(fields)) {
      field.error.textContent = '';
      body[name] = read(field.input, field.property);
    }

    const answer = await fetch('/guests', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
    const content = await answer.json();
    if (answer.ok) {
      result.textContent = `Registered with number ${content.guestId}.`;
      return;
    }

    result.textContent = `The server refused it (${answer.status}).`;
    for (const { field = '', message } of content.errors ?? []) {
      // "FullName" or "Workshops[0]" of the server is "fullName" or "workshops" of the form.
      const name = Object.keys(fields).find(key => key.toLowerCase() === field.replace(/\[\d+\].*$/, '').toLowerCase());
      if (name) fields[name].error.textContent += `${message} `;
      else result.textContent += ` ${message}`;
    }
  });
}

if (typeof document !== 'undefined') start();
